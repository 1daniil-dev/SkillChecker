using SkillChecker.Common.Models;

namespace SkillChecker.ViewModels
{
    public partial class MainViewModel
    {
        private readonly HashSet<int> _flagged = new HashSet<int>();

        public string FlagLabel => _flagged.Contains(_currentQuestionIndex) ? "Снять отметку" : "Отметить";

        private void ToggleFlag()
        {
            if (!_flagged.Add(_currentQuestionIndex))
            {
                _flagged.Remove(_currentQuestionIndex);
            }
            RefreshNavigation();
        }

        private void ShowReview()
        {
            RefreshNavigation();
            AppState = AppState.Review;
        }

        private void RefreshNavigation()
        {
            List<ReviewItem> items = new List<ReviewItem>();
            OnPropertyChanged(nameof(FlagLabel));

            for (int i = 0; i < _questions.Count; i++)
            {
                bool isAnswered;
                if (_questions[i].Type == QuestionTypes.Text)
                {
                    string saved = i < _textAnswers.Count ? _textAnswers[i] : "";
                    isAnswered = saved != null && saved.Length > 0;
                }
                else
                {
                    isAnswered = _selectedAnswers[i].Count > 0;
                }

                ReviewItem item = new ReviewItem();
                item.Number = (i + 1).ToString();
                item.QuestionText = _questions[i].Text;
                item.IsAnswered = isAnswered;
                item.Index = i;
                item.IsFlagged = _flagged.Contains(i);
                item.IsCurrent = i == _currentQuestionIndex;
                item.ReviewAccessibilityName = "Вопрос " + (i + 1) + ": " + _questions[i].Text + (isAnswered ? ", отвечен" : ", не отвечен");
                if (item.IsFlagged) item.ReviewAccessibilityName += ", отмечен";
                if (item.IsCurrent) item.ReviewAccessibilityName += ", текущий";
                items.Add(item);
            }

            ReviewItems = items;
        }

        private void ExecuteSubmit(object? parameter)
        {
            ShowResult();
        }
    }
}
