using System.IO;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Threading;
using SkillChecker.Common.Protocol;

namespace SkillChecker.ViewModels
{
    public partial class MainViewModel
    {
        private readonly DispatcherTimer _retryTimer = new DispatcherTimer();
        private SubmissionAttempt? _pendingSubmission;
        private bool _timedOut;
        private bool _retryOnReconnect;
        private int _retryCount;

        public bool SubmissionPending => _pendingSubmission != null;
        public Visibility RetryVisibility => SubmissionPending && _clientService.SupportsSubmissionRecovery
            ? Visibility.Visible : Visibility.Collapsed;

        private void ShowResult(bool timedOut = false)
        {
            if (Busy || SubmissionPending || (AppState != AppState.Testing && AppState != AppState.Review))
                return;

            SaveCurrentAnswer();
            _testTimer.Stop();
            _timedOut = timedOut;
            _retryCount = 0;
            var answers = _selectedAnswers.ConvertAll(indices => new List<int>(indices));
            var work = new Submission(StudentName, StudentGroup, _selectedTestName, answers,
                new List<string>(_textAnswers), _run?.Id) { AttemptId = _attemptId };
            _pendingSubmission = new SubmissionAttempt(Guid.NewGuid(), work);
            OnPropertyChanged(nameof(SubmissionPending));
            OnPropertyChanged(nameof(RetryVisibility));
            ResultItems = new List<ResultItem>();
            IsPerfectScore = false;
            ScoreLevel = 0;
            SendPendingSubmission();
        }

        private async void SendPendingSubmission()
        {
            if (Busy || _pendingSubmission is not { } attempt) return;
            _retryTimer.Stop();
            _retryOnReconnect = false;
            Busy = true;
            ResultScore = "…";
            ResultCorrect = "Отправляем ответы. Ждём подтверждения от сервера.";
            AppState = AppState.Result;

            try
            {
                if (SeparateReview)
                {
                    var receipt = await _clientService.SubmitForReceiptAsync(attempt);
                    if (_pendingSubmission != attempt) return;
                    receipt.Validate(attempt.Id, _questions.Count);
                    _attemptId = null;
                    ClearSubmission();
                    await ConfirmGradeAsync(receipt);
                    return;
                }
                var grade = await _clientService.SubmitAnswersAsync(attempt);
                if (_pendingSubmission != attempt) return;
                DisplayGrade(grade, _timedOut);
                _attemptId = null;
                ClearSubmission();
                if (!_awaitReview) EndConnection();
            }
            catch (Exception ex)
            {
                if (_pendingSubmission != attempt) return;
                if (!_clientService.SupportsSubmissionRecovery)
                {
                    ClearSubmission();
                    EndConnection();
                    ResultScore = "Ошибка";
                    ResultCorrect = "Сервер не поддерживает повторную сдачу. Уточните результат у преподавателя. " + ex.Message;
                }
                else if (ex is IOException or SocketException or OperationCanceledException or TimeoutException)
                {
                    ResultScore = "Нет связи";
                    ResultCorrect = "Сдача не подтверждена. Не закрывайте приложение. " +
                        "После восстановления связи отправим их автоматически.";
                    _retryOnReconnect = true;
                    if (_retryCount < 3)
                    {
                        _retryTimer.Interval = TimeSpan.FromSeconds(Math.Pow(2, _retryCount));
                        _retryCount++;
                        _retryTimer.Start();
                    }
                }
                else
                {
                    ResultScore = "Ошибка";
                    ResultCorrect = "Сдача не подтверждена. " + ex.Message +
                        " Не закрывайте приложение. Обратитесь к преподавателю.";
                }
            }
            finally
            {
                Busy = false;
            }
        }

        private void ClearSubmission()
        {
            _retryTimer.Stop();
            _retryOnReconnect = false;
            _pendingSubmission = null;
            OnPropertyChanged(nameof(SubmissionPending));
            OnPropertyChanged(nameof(RetryVisibility));
        }

        public bool ConfirmLeaving(string action = "Выйти")
        {
            if (!SubmissionPending && AppState is not (AppState.Testing or AppState.Review)) return true;

            var state = AppState;
            var dialog = SubmissionPending
                ? Desktop.NoticeWindow.CreateExit("Сдача не подтверждена",
                    "Сервер ещё не подтвердил получение работы. При выходе ответы могут быть потеряны.",
                    action, "Остаться")
                : Desktop.NoticeWindow.CreateExit("Выйти из тестирования?",
                    "Ваша работа ещё не сдана.\nПри выходе все ответы будут потеряны.",
                    action, "Продолжить работу");

            // Во время диалога таймер может запустить сдачу, а сервер — подтвердить её.
            void OnStateChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
            {
                if (dialog.IsVisible && (args.PropertyName == nameof(SubmissionPending) || AppState != state))
                    dialog.Close();
            }

            PropertyChanged += OnStateChanged;
            try { return dialog.ShowDialog() == true; }
            finally { PropertyChanged -= OnStateChanged; }
        }
    }
}
