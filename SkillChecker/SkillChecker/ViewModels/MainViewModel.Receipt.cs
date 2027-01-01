using System.Runtime.CompilerServices;
using SkillChecker.Common.Protocol;

[assembly: InternalsVisibleTo("SkillChecker.Desktop.Tests")]

namespace SkillChecker.ViewModels
{
    public partial class MainViewModel
    {
        internal bool SeparateReview { get; set; }
        private SubmissionReceipt? _reviewReceipt;
        private bool _readingReview;

        private async Task ConfirmGradeAsync(SubmissionReceipt receipt)
        {
            ResultScore = receipt.Score + "%";
            _reviewReceipt = receipt;
            _awaitReview = receipt.Review == ReviewStatus.Pending;
            ResultCorrect = $"Работа принята. Верно {receipt.CorrectAnswers}/{receipt.Total}. " +
                (_awaitReview ? "Разбор появится после завершения тестирования для группы." : "Загружаем разбор.");
            if (_awaitReview) return;
            if (receipt.Review == ReviewStatus.Unavailable)
            {
                ReviewUnavailable();
                return;
            }
            await LoadReviewAsync(receipt);
        }

        private async void RetryReview()
        {
            if (!Busy && _reviewReceipt != null && IsConnected)
                await LoadReviewAsync(_reviewReceipt);
        }

        private async Task LoadReviewAsync(SubmissionReceipt receipt)
        {
            if (_readingReview) return;
            _readingReview = true;
            _awaitReview = false;
            try
            {
                var grade = await _clientService.ReviewAsync(receipt.SubmissionId);
                if (_reviewReceipt != receipt) return;
                if (grade.Answers.Count != receipt.Total || grade.CorrectAnswers != receipt.CorrectAnswers ||
                    grade.Score != receipt.Score)
                    throw new ProtocolException("Разбор не соответствует принятой работе.");
                DisplayGrade(grade, _timedOut);
                _reviewReceipt = null;
                EndConnection();
            }
            catch (Exception ex) when (ex is ServerReplyException or ProtocolException)
            {
                if (_reviewReceipt == receipt) ReviewUnavailable();
            }
            catch (Exception)
            {
                if (_reviewReceipt == receipt)
                    ResultCorrect = "Работа принята. После восстановления связи повторим загрузку разбора.";
            }
            finally
            {
                _readingReview = false;
            }
        }

        private void ReviewUnavailable()
        {
            _reviewReceipt = null;
            ResultCorrect = "Работа принята. Разбор больше недоступен.";
            EndConnection();
        }
    }
}
