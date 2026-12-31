using System.Windows;
using SkillChecker.Common.Protocol;
using SkillCheckerServer;
using SkillChecker.Teacher.Models;

namespace SkillChecker.Teacher.ViewModels
{
    public record Participant(Guid Id, string Name, string Group, string Progress, string Status, string Score, Guid? SubmissionId)
    {
        public int Number { get; init; }
        public string Correct { get; init; } = "—";
        public double Fraction { get; init; }
        public bool Offline => Status == "Нет связи";
        public bool Done => SubmissionId != null;
        public Visibility Details => SubmissionId == null ? Visibility.Collapsed : Visibility.Visible;
    }

    public partial class TeacherViewModel
    {
        public RoomSnapshot? Room { get; private set; }
        public List<RunReport> History { get; private set; } = new();
        public List<Participant> Participants { get; private set; } = new();
        public Guid? ReportId { get; private set; }
        public List<string> Allowed { get; private set; } = new();
        private bool _allHistory;
        public Visibility QuickActionsVisible => Show(!_allHistory);
        public string HistoryTitle => _allHistory ? "История тестирований" : "Недавние тестирования";
        public string HistoryAction => _allHistory ? "←  Назад" : "Вся история   →";
        public IEnumerable<RunReport> ShownHistory => _allHistory ? History : History.Take(3);

        public void ToggleHistory()
        {
            _allHistory = !_allHistory;
            OnPropertyChanged(nameof(QuickActionsVisible));
            OnPropertyChanged(nameof(HistoryTitle));
            OnPropertyChanged(nameof(HistoryAction));
            OnPropertyChanged(nameof(ShownHistory));
        }

        public Visibility NoHistory => Show(History.Count == 0);
        public Visibility HomeVisible => Show(Room == null && ReportId == null && Allowed.Count == 0);
        public Visibility AccessVisible => Show(Allowed.Count > 0);
        public Visibility RoomVisible => Show(Room != null || ReportId != null);
        public Visibility WaitingVisible => Show(Room?.State.Stage == RunStage.Waiting);
        public Visibility RunningVisible => Show(Room?.State.Stage == RunStage.Running);
        public Visibility ReportVisible => Show(ReportId.HasValue);
        public Visibility ClockVisible => Show(Room != null && ReportId == null);
        public RunReport? Report => History.FirstOrDefault(item => item.Id == ReportId);
        public RunOptions? RepeatOptions => Room?.Options ?? Report?.Options;
        public Visibility RepeatVisible => Show(ReportId.HasValue && RepeatOptions != null);
        public int OnlineCount => Participants.Count(item => !item.Offline);
        public bool CanStart => WaitingVisible == Visibility.Visible && OnlineCount > 0;
        private bool _missedSchedule;
        private static Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;
        public string RoomTitle => ReportId.HasValue ? "Тестирование завершено" :
            Room?.State.Stage == RunStage.Waiting ? "Комната ожидания" : "Тестирование идёт";
        public string RoomTest => Room?.State.Test ?? Report?.Test ?? "";
        public string StudentName => Participants.FirstOrDefault()?.Name ?? "Учащийся";
        public string StudentGroup => RoomGroup;
        public string Initials => string.Concat(StudentName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(s => char.ToUpper(s[0])));
        public string WaitTestName => RoomTest;
        public string WaitTimeText => RoomQuestions + "     ·     " + RoomDuration;
        public string WaitCountdownText => RoomTimer;
        public string WaitDate => RoomDate;
        public string WaitTitle => Room?.State.StartAt == null ? "Ожидание преподавателя" : "До начала тестирования";
        public string WaitHint => Room?.State.StartAt == null ?
            "Когда преподаватель запустит тестирование, первый вопрос откроется автоматически." : "Тест начнётся автоматически.";
        public Visibility ManualWait => Show(Room?.State.StartAt == null);
        public Visibility ScheduledWait => Show(Room?.State.StartAt != null);
        public Visibility LegacyStart => Visibility.Collapsed;
        public bool CanLeaveRoom => false;
        public object? RestartCommand => null;
        public object? StartFromWaitCommand => null;
        public Visibility CodeHint => Show(_server.Lesson.Code != null);
        public string RoomGroup => Room?.State.Group ?? Report?.Group ?? "";
        public string RoomQuestions => "Вопросов — " + (Room?.State.Questions ?? Report?.Questions ?? 0);
        public string RoomDuration => RepeatOptions == null ? ReportDate : RepeatOptions.Minutes + " мин";
        public string RoomTimer { get; private set; } = "";
        public string RoomHint { get; private set; } = "";
        public string RoomDate => Room?.State.StartAt is DateTimeOffset at ? at.LocalDateTime.ToString("dd.MM.yyyy   ·   HH:mm") : "";
        public string RoomClockLabel => Room?.State.StartAt == null ? "Назначить время" : "Изменить время";
        public double ClockFraction { get; private set; }
        public string RoomCount => ReportId.HasValue ?
            Report?.Options == null ? $"Сдано работ — {Overview.Submissions}" :
            $"Сдано {Overview.Submissions} из {Participants.Count} работ" :
            WaitingVisible == Visibility.Visible ? $"На связи {OnlineCount} / {Participants.Count}" : Participants.Count.ToString();
        public string ReportDate => Report?.Date ?? "";
        public Visibility EmptyList => Show(VisibleRows.Count == 0);
        public List<Participant> VisibleRows { get; private set; } = new();
        private int _filter;
        public Visibility WorkVisible => Show(WaitingVisible != Visibility.Visible);
        public string ColumnTwo => WaitingVisible == Visibility.Visible ? "Группа" : ReportId.HasValue ? "Отвечено" : "Прогресс";
        public string ColumnThree => WaitingVisible == Visibility.Visible ? "Подключение" : ReportId.HasValue ? "Верно" : "Статус";
        public string ScoreHeading => WaitingVisible == Visibility.Visible ? "" : "Балл";
        public string ActiveLabel => "Проходят · " + Participants.Count(x => !x.Done && !x.Offline);
        public string DoneLabel => "Завершили · " + Participants.Count(x => x.Done);
        public string LostLabel => "Нет связи · " + Participants.Count(x => x.Offline);
        public void FilterParticipants(int filter)
        {
            _filter = filter;
            var rows = filter switch
            {
                1 => Participants.Where(x => !x.Done && !x.Offline).ToList(),
                2 => Participants.Where(x => x.Done).ToList(),
                3 => Participants.Where(x => x.Offline).ToList(),
                _ => Participants
            };
            if (!VisibleRows.SequenceEqual(rows))
            {
                VisibleRows = rows;
                OnPropertyChanged(nameof(VisibleRows));
            }
            OnPropertyChanged(nameof(EmptyList));
        }

        public IEnumerable<Models.TestInfo> OpenTests => Tests.Where(test => Allowed.Contains(test.Name));

        public void SetAccess(List<string> names)
        {
            _server.OpenAccess(names);
            Allowed = names;
            RefreshRoom(true);
        }

        public void CreateRoom(RunOptions options)
        {
            _server.CreateRoom(options);
            _missedSchedule = false;
            RefreshRoom(true);
        }

        public void StartRoom(int confirmedOffline)
        {
            _server.UpdateRoom((run, now) =>
            {
                var live = _server.Monitor.Snapshot();
                int lost = run.Members.Count(id => !live.Any(x =>
                    x.Progress.SessionId == id && x.Connected));
                if (lost > confirmedOffline)
                    throw new InvalidOperationException("Состав подключённых изменился. Проверьте список участников перед запуском.");
                run.Start(now);
            });
            RefreshRoom(true);
        }

        public void ChangeRoom(Action<TestingSession, DateTimeOffset> action)
        {
            _server.UpdateRoom(action);
            _missedSchedule = false;
            RefreshRoom(true);
        }

        public void DeleteReport(Guid id, int expectedCount)
        {
            if (ReportId != id) throw new InvalidOperationException("Откройте нужный запуск заново.");
            _server.DeleteRun(id, expectedCount);
            Room = null;
            ReportId = null;
            SelectedResult = null;
            LoadResults();
            RefreshRoom(true);
        }

        public void OpenHistory(Guid? id)
        {
            if (Room != null) _server.CloseRoom();
            Room = null;
            ReportId = id;
            RefreshOverview();
            RefreshRoom(true);
        }

        private void RefreshRoom(bool force = false)
        {
            var next = _server.GetRoom();
            if (!force && next == null) return;
            if (!force && next?.State.Stage == RunStage.Finished && ReportId == next.State.Id) return;
            if (next != null && next.State.Stage == RunStage.Finished && ReportId != next.State.Id)
            {
                ReportId = next.State.Id;
                RefreshOverview();
            }
            if (next?.State.Stage != RunStage.Running) _filter = 0;
            if (Room?.State.StartAt is DateTimeOffset previous && previous <= DateTimeOffset.UtcNow &&
                next?.State.Stage == RunStage.Waiting && next.State.StartAt == null)
                _missedSchedule = true;
            Room = next;
            var rows = new List<Participant>();
            if (ReportId.HasValue && Report is RunReport report)
            {
                foreach (var entry in report.Entries)
                {
                    var work = entry.Work;
                    rows.Add(new Participant(entry.Id, entry.Name, entry.Group,
                        work == null ? "—" : $"{work.Answered}/{work.TotalQuestions}",
                        work == null ? "Нет работы" : "Завершил", work?.ScoreText ?? "Нет работы", work?.SubmissionId)
                        { Number = rows.Count + 1, Correct = work?.CorrectText ?? "—" });
                }
            }
            else if (Room != null && !ReportId.HasValue)
            {
                var state = Room.State;
                RoomHint = state.Stage == RunStage.Waiting ?
                    state.StartAt.HasValue ? "До начала тестирования" : _missedSchedule ? "Старт отложен — не было участников" : "Старт по команде преподавателя" :
                    Room.Options.Individual ? "До последнего завершения" : "Осталось времени";
                var seconds = state.SecondsLeft ?? (state.StartAt.HasValue ?
                    Math.Max(0, (int)Math.Ceiling((state.StartAt.Value - DateTimeOffset.UtcNow).TotalSeconds)) : -1);
                RoomTimer = seconds < 0 ? "Ручной запуск" : $"{seconds / 60:00}:{seconds % 60:00}";
                ClockFraction = Math.Clamp(seconds / (60.0 * state.Minutes), 0, 1);
                var live = _server.Monitor.Snapshot();
                foreach (var member in Room.Members)
                {
                    var item = live.Find(x => x.Progress.SessionId == member.Id);
                    string status = member.Score.HasValue ? "Завершил" :
                        item?.Connected != true ? "Нет связи" : state.Stage == RunStage.Waiting ? "На связи" :
                        item.Progress.Stage == StudentStage.Reviewing ? "Проверяет" : "Проходит";
                    var result = member.SubmissionId == null ? null : Results.FirstOrDefault(r => r.SubmissionId == member.SubmissionId);
                    int answered = result?.Answered ?? item?.Progress.Answered ?? 0;
                    rows.Add(new Participant(member.Id, member.Name, member.Group,
                        $"{answered}/{state.Questions}",
                        status, member.Score?.ToString("0.#") is string score ? score + "%" : "—", member.SubmissionId)
                    {
                        Number = rows.Count + 1,
                        Correct = result?.CorrectText ?? "—",
                        Fraction = (double)answered / state.Questions
                    });
                }
            }
            if (!Participants.SequenceEqual(rows)) Participants = rows;
            FilterParticipants(_filter);
            foreach (var property in new[] { nameof(HomeVisible), nameof(RoomVisible), nameof(WaitingVisible),
                nameof(RunningVisible), nameof(ReportVisible), nameof(ClockVisible), nameof(RepeatVisible), nameof(RoomTitle),
                nameof(RoomTest), nameof(RoomGroup), nameof(RoomQuestions), nameof(RoomDuration), nameof(RoomHint), nameof(RoomTimer), nameof(Participants),
                nameof(CanStart), nameof(OnlineCount), nameof(RoomDate), nameof(RoomClockLabel), nameof(ClockFraction), nameof(ReportDate),
                nameof(StudentName), nameof(Initials), nameof(WaitCountdownText), nameof(WaitDate), nameof(WaitTitle),
                nameof(WaitHint), nameof(ManualWait), nameof(ScheduledWait),
                nameof(ColumnTwo), nameof(ColumnThree), nameof(ScoreHeading), nameof(WorkVisible),
                nameof(ActiveLabel), nameof(DoneLabel), nameof(LostLabel), nameof(RoomCount), nameof(AccessVisible), nameof(OpenTests) })
                OnPropertyChanged(property);
        }
    }
}
