using SkillChecker.Common.Models;
using SkillChecker.Data;
using SkillChecker.Common.Protocol;

namespace SkillCheckerServer
{
    public sealed record RoomMember(Guid Id, string Name, string Group, double? Score, Guid? SubmissionId = null);
    public sealed record RoomSnapshot(RunState State, RunOptions Options, List<RoomMember> Members);
    public sealed record ShutdownStatus(RunOptions? Room, RunStage? Stage, int Participants, int Submitted,
        int OpenTests, int IndependentAttempts);

    public partial class Server
    {
        private TestingSession? _run;
        private List<Question> _runQuestions = new();
        private int? RunVersionId => (_runQuestions as VersionQuestions)?.VersionId;
        private readonly Dictionary<Guid, RoomMember> _members = new();
        private readonly Dictionary<Guid, Grade> _grades = new();
        private sealed record PendingReview(Guid SubmissionId, DateTimeOffset Until, SessionReply Reply);
        private readonly Dictionary<Guid, PendingReview> _reviews = new();
        private HashSet<string>? _access;

        private int _savedCount = -1;
        private int _savedMinutes;

        private void SaveRoster()
        {
            if (_run?.StartedAt is not DateTimeOffset start) return;
            int count = _run.Members.Count();
            if (_savedCount == count && _savedMinutes == _run.Options.Minutes) return;
            var participants = new List<RunParticipant>();
            foreach (var id in _run.Members)
            {
                var member = _members[id];
                participants.Add(new RunParticipant(id, member.Name, member.Group));
            }
            Runs.Save(_run.Id, RunVersionId ?? throw new InvalidOperationException("Не найдена версия теста."), start.UtcDateTime,
                new RunDetails(_run.Options, _runQuestions.Count, participants));
            _savedCount = count;
            _savedMinutes = _run.Options.Minutes;
        }

        private readonly HashSet<int> _checkedVersions = new();

        private void CheckDistribution(string name, VersionQuestions questions)
        {
            if (_checkedVersions.Contains(questions.VersionId)) return;
            if (TestTransferSize.Warning(name, questions) is string warning)
                throw new InvalidOperationException(warning);
            _checkedVersions.Add(questions.VersionId);
        }

        public void OpenAccess(IEnumerable<string> names)
        {
            lock (_stateLock)
            {
                if (_run != null) throw new InvalidOperationException("Сначала закройте тестирование.");
                var requested = new HashSet<string>(names);
                foreach (string name in requested)
                    CheckDistribution(name, Library.Read(name));
                _access = requested;
                SettingsChanged?.Invoke();
            }
        }

        public void CreateRoom(RunOptions options)
        {
            lock (_stateLock)
            {
                if (_run != null || _access?.Count > 0) throw new InvalidOperationException("Сначала закройте предыдущий доступ.");
                if (!Library.Exists(options.Test)) throw new InvalidOperationException("Выберите непустой тест.");
                var questions = Library.Read(options.Test);
                CheckDistribution(options.Test, questions);
                _run = new TestingSession(options, DateTimeOffset.UtcNow, Monitor.IsOnline);
                _savedCount = -1;
                _runQuestions = questions;
                SettingsChanged?.Invoke();
            }
        }

        public void UpdateRoom(Action<TestingSession, DateTimeOffset> action)
        {
            lock (_stateLock)
            {
                if (_run == null) throw new InvalidOperationException("Нет тестирования.");
                var now = DateTimeOffset.UtcNow;
                _run.Advance(now);
                action(_run, now);
                SaveRoster();
                SettingsChanged?.Invoke();
            }
        }

        public ShutdownStatus? GetShutdownStatus()
        {
            lock (_stateLock)
            {
                var now = DateTimeOffset.UtcNow;
                var room = _run;
                if (room?.Stage == RunStage.Finished && !room.Members.Any(id => room.CanSubmit(id, now) || _incoming.Values.Contains(id)))
                    room = null;

                int open = _access?.Count ?? 0;
                // После закрытия доступа ранее начатые работы ещё можно сдать.
                RemoveExpiredAttempts(now, Environment.TickCount64);
                int attempts = _independent.Count;
                if (room == null && open == 0 && attempts == 0) return null;
                return new ShutdownStatus(room?.Options, room?.Stage, room?.Members.Count() ?? 0,
                    room?.Members.Count(_grades.ContainsKey) ?? 0, open, attempts);
            }
        }

        public void DeleteWork(Guid submissionId)
        {
            lock (_stateLock)
            {
                if (_members.Values.Any(member => member.SubmissionId == submissionId))
                    throw new InvalidOperationException("Перед удалением работы закройте текущее тестирование.");
                Works.Delete(submissionId);
                _grants.Remove(submissionId);
                foreach (var review in _reviews)
                    if (review.Value.SubmissionId == submissionId) _reviews.Remove(review.Key);
            }
        }

        public void ClearHistory()
        {
            lock (_stateLock)
            {
                if (_run != null || _access?.Count > 0)
                    throw new InvalidOperationException("Сначала закройте текущее тестирование или самостоятельный доступ.");
                Works.Clear();
                _grants.Clear();
                _reviews.Clear();
            }
        }

        public void DeleteRun(Guid id, int expectedCount)
        {
            lock (_stateLock)
            {
                if (_run != null && (_run.Id != id || _run.Stage != RunStage.Finished))
                    throw new InvalidOperationException("Сначала завершите текущее тестирование.");
                if (Works.List().Count(w => w.RunId == id) != expectedCount)
                    throw new InvalidOperationException("Число работ изменилось. Обновите результаты и повторите удаление.");
                if (_run != null) CloseRoom();
                Works.DeleteRun(id);
                foreach (var grant in _grants)
                    if (grant.Value.Run == id) _grants.Remove(grant.Key);
                foreach (var review in _reviews.Where(pair => pair.Value.Reply.State?.Id == id).ToList())
                    _reviews.Remove(review.Key);
            }
        }

        public void CloseRoom()
        {
            lock (_stateLock)
            {
                if (_run?.Stage == RunStage.Running) throw new InvalidOperationException("Сначала завершите тестирование.");
                if (_run?.Stage == RunStage.Finished)
                {
                    var now = DateTimeOffset.UtcNow;
                    if (_run.Members.Any(id => _run.CanSubmit(id, now) || _incoming.Values.Contains(id)))
                        throw new InvalidOperationException("Сервер принимает последние работы. Подождите до 10 секунд.");
                    SaveRoster();
                    foreach (var item in _reviews)
                        if (item.Value.Until <= now) _reviews.Remove(item.Key);
                    foreach (var member in _members.Values)
                    {
                        if (member.SubmissionId is not Guid submissionId) continue;
                        if (_grants.TryGetValue(submissionId, out var grant))
                            _grants[submissionId] = grant with { Until = now.AddMinutes(10) };
                        var reply = new SessionReply(StateFor(_run, member.Id, now), SeparateReview ? null : _grades[member.Id]);
                        _reviews[member.Id] = new PendingReview(submissionId, now.AddMinutes(10), reply);
                    }
                }
                _members.Clear();
                _grades.Clear();
                _run = null;
                _access = new HashSet<string>();
                SettingsChanged?.Invoke();
            }
        }

        private RunState StateFor(TestingSession run, Guid id, DateTimeOffset now)
        {
            var o = run.Options;
            return new RunState(run.Id, run.Stage, o.Test, o.Group, o.Minutes, _runQuestions.Count,
                o.StartAt, run.Remaining(id, now), run.CanReview, now, run.StoppedEarly);
        }

        public RoomSnapshot? GetRoom()
        {
            lock (_stateLock)
            {
                if (_run == null) return null;
                var now = DateTimeOffset.UtcNow;
                _run.Advance(now);
                SaveRoster();
                var members = new List<RoomMember>();
                foreach (var id in _run.Members) members.Add(_members[id]);
                return new RoomSnapshot(StateFor(_run, Guid.Empty, now), _run.Options, members);
            }
        }

        private ProtocolMessage SessionStatus(ProtocolMessage request, long connection, Guid id)
        {
            var progress = Monitor.Find(connection, id);
            if (progress == null) return request.Error("Подключитесь к преподавателю.");
            if (_reviews.TryGetValue(id, out var saved) && saved.Until > DateTimeOffset.UtcNow)
                return request.Reply(RunState.Command, saved.Reply);
            if (_run == null) return request.Reply(RunState.Command, new SessionReply(null));
            if (request.Payload.ValueKind == System.Text.Json.JsonValueKind.String &&
                request.Body<Guid>() is var expected && expected != Guid.Empty && expected != _run.Id)
                return request.Error("Тестирование закрыто.");
            if (!string.Equals(progress.Group.Trim(), _run.Options.Group.Trim(), StringComparison.OrdinalIgnoreCase))
                return request.Error("Тестирование проводится для другой группы.");
            var now = DateTimeOffset.UtcNow;
            if (_run.WasRemoved(id)) return request.Error("Вы исключены из комнаты ожидания.");
            if (!_run.Join(id, now)) return request.Error("Вход в тестирование закрыт.");
            _members.TryAdd(id, new RoomMember(id, progress.StudentName, progress.Group, null));
            SaveRoster();
            if (request.Type == RunState.Leave)
            {
                if (_run.Stage != RunStage.Waiting) return request.Error("Тестирование уже началось.");
                _run.Remove(id);
                return request.Reply(RunState.Leave, true);
            }
            _grades.TryGetValue(id, out var grade);
            return request.Reply(RunState.Command, new SessionReply(StateFor(_run, id, now), !SeparateReview && _run.CanReview ? grade : null));
        }

        private ProtocolMessage SessionQuestions(ProtocolMessage request, long connection, Guid id)
        {
            var test = request.Body<SessionTest>();
            var now = DateTimeOffset.UtcNow;
            _run?.Advance(now);
            if (_run == null || _run.Id != test.Id || _run.Options.Test != test.Name ||
                Monitor.Find(connection, id) == null || _grades.ContainsKey(id) ||
                _run.Stage != RunStage.Running || _run.Remaining(id, now) is not > 0)
                return request.Error("Тестирование недоступно.");
            var views = new List<QuestionView>();
            foreach (var q in _runQuestions)
                views.Add(new QuestionView { Text = q.Text, Type = q.Type, Options = q.Options });
            return request.Reply(Commands.TestData, new TestContent(views, null, _run.Options.Minutes, SupportsSubmissionRecovery: true));
        }
    }
}
