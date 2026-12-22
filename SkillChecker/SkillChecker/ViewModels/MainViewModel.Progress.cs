using System.Windows.Threading;
using SkillChecker.Common.Protocol;

namespace SkillChecker.ViewModels
{
    public partial class MainViewModel
    {
        private readonly DispatcherTimer _progressTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
        private Guid _session;

        private void UpdateProgress()
        {
            if (!IsConnected || AppState == AppState.Result) return;
            var progress = new StudentProgress(_session, StudentName, StudentGroup);
            if (AppState == AppState.Wait)
                progress = progress with { Stage = StudentStage.Waiting, TestName = WaitTestName };
            if (AppState is AppState.Testing or AppState.Review)
            {
                int answered = 0;
                for (int i = 0; i < _questions.Count; i++)
                {
                    bool hasAnswer = i == _currentQuestionIndex && AppState == AppState.Testing
                        ? CurrentHasAnswer()
                        : _selectedAnswers[i].Count != 0 || !string.IsNullOrWhiteSpace(_textAnswers[i]);
                    if (hasAnswer) answered++;
                }
                progress = progress with
                {
                    Stage = AppState == AppState.Review ? StudentStage.Reviewing : StudentStage.Testing,
                    TestName = SelectedTestName,
                    Total = _questions.Count,
                    Answered = answered,
                    SecondsLeft = _testTimeMinutes > 0
                        ? Math.Max(0, (int)Math.Ceiling((_testEndTime - DateTime.Now).TotalSeconds)) : null
                };
            }
            _clientService.SetProgress(progress);
        }

        private bool CurrentHasAnswer()
        {
            if (_isCurrentText) return !string.IsNullOrWhiteSpace(_currentTextAnswer);
            if (_isCurrentMultiple) return _currentMultipleSelected.Count > 0;
            return _selectedOptionIndex >= 0;
        }
    }
}
