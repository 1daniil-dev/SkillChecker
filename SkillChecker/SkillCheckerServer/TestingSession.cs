using SkillChecker.Common.Models;
using SkillChecker.Common.Protocol;

namespace SkillCheckerServer
{
    public sealed class TestingSession
    {
        private readonly Dictionary<Guid, DateTimeOffset?> _deadlines = new();
        private readonly HashSet<Guid> _removed = new();
        private readonly HashSet<Guid> _submitted = new();
        private readonly Func<Guid, bool> _connected;
        private DateTimeOffset? _started;
        private DateTimeOffset? _entryUntil;
        public DateTimeOffset? StartedAt => _started;
        public bool CanStart => Stage == RunStage.Waiting && _deadlines.Keys.Any(_connected);
        private DateTimeOffset? _finished;

        public Guid Id { get; } = Guid.NewGuid();
        public RunOptions Options { get; private set; }
        public RunStage Stage { get; private set; }
        public IEnumerable<Guid> Members => _deadlines.Keys;
        public bool CanReview => Options.ImmediateReview || Stage == RunStage.Finished;

        public TestingSession(RunOptions options, DateTimeOffset now, Func<Guid, bool>? connected = null)
        {
            _connected = connected ?? (_ => true);
            if (string.IsNullOrWhiteSpace(options.Test) || string.IsNullOrWhiteSpace(options.Group) ||
                options.Group.Length > 128 || !TestSettings.IsValidLimit(options.Minutes) ||
                options.StartAt <= now || (options.Individual && !options.AllowLate))
                throw new ArgumentException("Проверьте группу, длительность и время начала.");
            Options = options;
        }

        public void Advance(DateTimeOffset now)
        {
            if (Stage == RunStage.Waiting && Options.StartAt is DateTimeOffset start && now >= start)
            {
                if (CanStart) Start(start);
                else Options = Options with { StartAt = null };
            }
            if (Stage != RunStage.Running) return;
            var end = EndTime();
            if (now >= end) Finish(end);
        }

        private DateTimeOffset EndTime()
        {
            var end = _started!.Value.AddMinutes(Options.Minutes);
            foreach (var item in _deadlines)
                if (!_submitted.Contains(item.Key) && item.Value > end) end = item.Value.Value;
            return end;
        }

        public void Schedule(DateTimeOffset? start, DateTimeOffset now)
        {
            Advance(now);
            if (Stage != RunStage.Waiting || start <= now)
                throw new InvalidOperationException("Укажите будущее время до запуска тестирования.");
            Options = Options with { StartAt = start };
        }

        public bool Join(Guid student, DateTimeOffset now)
        {
            Advance(now);
            if (student == Guid.Empty || _removed.Contains(student)) return false;
            if (_deadlines.ContainsKey(student)) return true;
            if (Stage == RunStage.Finished || (Stage == RunStage.Running &&
                (!Options.AllowLate || now >= _entryUntil))) return false;
            _deadlines.Add(student, _started == null ? null :
                (Options.Individual ? now : _started.Value).AddMinutes(Options.Minutes));
            return true;
        }

        public void Remove(Guid student)
        {
            if (Stage != RunStage.Waiting) throw new InvalidOperationException("Тестирование уже началось.");
            if (_deadlines.Remove(student)) _removed.Add(student);
        }

        public void Start(DateTimeOffset now)
        {
            if (Stage != RunStage.Waiting) throw new InvalidOperationException("Тестирование уже началось.");
            if (!CanStart) throw new InvalidOperationException("Нет подключённых участников.");
            _entryUntil = now.AddMinutes(Options.Minutes);
            Stage = RunStage.Running;
            _started = now;
            foreach (var id in _deadlines.Keys)
                _deadlines[id] = now.AddMinutes(Options.Minutes);
        }

        public void Extend(int minutes, DateTimeOffset now)
        {
            Advance(now);
            if (Stage != RunStage.Running || minutes is < 1 or > 60 || !TestSettings.IsValidLimit(Options.Minutes + minutes))
                throw new InvalidOperationException("Невозможно продлить тестирование.");
            if (now < _entryUntil) _entryUntil = _entryUntil?.AddMinutes(minutes);
            Options = Options with { Minutes = Options.Minutes + minutes };
            foreach (var id in _deadlines.Keys)
                if (_deadlines[id] > now && !_submitted.Contains(id))
                    _deadlines[id] = _deadlines[id]?.AddMinutes(minutes);
        }

        public bool StoppedEarly => _finished.HasValue && _finished.Value < EndTime();
        public bool WasRemoved(Guid id) => _removed.Contains(id);

        public void Finish(DateTimeOffset now)
        {
            if (Stage != RunStage.Running) throw new InvalidOperationException("Тестирование не идёт.");
            Stage = RunStage.Finished;
            _finished = now;
        }

        public int? Remaining(Guid student, DateTimeOffset now)
        {
            if (Stage == RunStage.Waiting) return null;
            if (Stage == RunStage.Finished) return 0;
            DateTimeOffset end;
            if (student == Guid.Empty) end = EndTime();
            else if (_deadlines.TryGetValue(student, out var own) && own.HasValue) end = own.Value;
            else return 0;
            return Math.Max(0, (int)Math.Ceiling((end - now).TotalSeconds));
        }

        public bool CanSubmit(Guid student, DateTimeOffset now)
        {
            Advance(now);
            if (!_deadlines.TryGetValue(student, out var deadline) || !deadline.HasValue ||
                _submitted.Contains(student)) return false;
            if (_finished < deadline) deadline = _finished;
            // Запас на доставку автоматической сдачи после сигнала остановки.
            return now <= deadline.Value.AddSeconds(10);
        }

        public void MarkSubmitted(Guid student) => _submitted.Add(student);
    }
}
