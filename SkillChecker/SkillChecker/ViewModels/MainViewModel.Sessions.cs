using System.Windows;
using SkillChecker.Common.Protocol;

namespace SkillChecker.ViewModels
{
    public partial class MainViewModel
    {
        private RunState? _run;
        private bool _syncing;
        private bool _awaitReview;
        public Visibility LegacyStart => _run == null ? Visibility.Visible : Visibility.Collapsed;
        public bool CanLeaveRoom => true;
        public string Initials => string.Concat(StudentName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(s => char.ToUpper(s[0])));
        public Visibility ManualWait => _run is { StartAt: null } ? Visibility.Visible : Visibility.Collapsed;
        public Visibility ScheduledWait => ManualWait == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        public string WaitTitle => _run?.StartAt != null || _run == null ? "До начала тестирования" : "Ожидание преподавателя";
        public string WaitDate => _run?.StartAt?.LocalDateTime.ToString("dd.MM.yyyy в HH:mm") ?? "";
        public string WaitHint => _run == null ? WaitButtonHelpText :
            _run.StartAt == null ? "Когда преподаватель запустит тестирование, первый вопрос откроется автоматически." :
            "Тест начнётся автоматически.";

        private void UpdateWaitCard()
        {
            foreach (var name in new[] { nameof(Initials), nameof(WaitHint), nameof(LegacyStart), nameof(ManualWait),
                nameof(ScheduledWait), nameof(WaitTitle), nameof(WaitDate) }) OnPropertyChanged(name);
        }

        private async void SyncRoom()
        {
            if (_syncing || Busy || SubmissionPending || !IsConnected) return;
            _syncing = true;
            var id = _session;
            try
            {
                var reply = await _clientService.SessionAsync(_run?.Id ?? Guid.Empty);
                if (id != _session || Busy || SubmissionPending || !IsConnected) return;
                var state = reply.State;
                if (_run != null && state?.Id != _run.Id)
                    throw new ServerReplyException("Преподаватель закрыл тестирование.");
                if (state == null) return;
                _run = state;
                if (_awaitReview)
                {
                    if (_reviewReceipt != null && state.CanReview)
                        await LoadReviewAsync(_reviewReceipt);
                    else if (reply.Review != null)
                    {
                        DisplayGrade(reply.Review, false);
                        EndConnection();
                    }
                    return;
                }
                if (AppState is AppState.Testing or AppState.Review)
                {
                    if (state.SecondsLeft is int seconds)
                    {
                        _testEndTime = DateTime.Now.AddSeconds(seconds);
                        UpdateTestTimer();
                    }
                    return;
                }
                if (state.Stage == RunStage.Finished || state.SecondsLeft == 0)
                    throw new ServerReplyException("Тестирование завершено.");
                SelectedTestName = state.Test;
                if (state.Stage == RunStage.Running)
                {
                    StartTestByName(state.Test);
                    return;
                }
                _waitTimer.Stop();
                WaitTestName = state.Test;
                WaitTimeText = $"Вопросов — {state.Questions}     ·     {state.Minutes} мин";
                int secondsLeft = state.StartAt is DateTimeOffset start ?
                    Math.Max(0, (int)Math.Ceiling((start - state.ServerTime).TotalSeconds)) : 0;
                WaitCountdownText = $"{secondsLeft / 60:00}:{secondsLeft % 60:00}";
                CanStartFromWait = false;
                UpdateWaitCard();
                if (AppState != AppState.Wait) AppState = AppState.Wait;
            }
            catch (ServerReplyException ex)
            {
                if (id != _session || Busy || SubmissionPending || !IsConnected) return;
                if (_awaitReview)
                {
                    _reviewReceipt = null;
                    _awaitReview = false;
                    ResultCorrect = "Работа принята. Разбор больше недоступен.";
                    EndConnection();
                }
                else
                {
                    _run = null;
                    Restart();
                    StatusMessage = ex.Message;
                }
            }
            catch (Exception ex)
            {
                if (id == _session) ConnectionNotice = ex.Message;
            }
            finally { _syncing = false; }
        }
    }
}
