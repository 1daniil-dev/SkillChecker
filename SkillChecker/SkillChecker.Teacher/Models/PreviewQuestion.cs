using System.ComponentModel;
using SkillChecker.Common.Models;

namespace SkillChecker.Teacher.Models
{
    public class PreviewOption : INotifyPropertyChanged
    {
        private bool _isSelected;

        public string DisplayText { get; set; } = "";
        public bool IsCorrect { get; set; }
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value)
                {
                    return;
                }
                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public class PreviewQuestion : INotifyPropertyChanged
    {
        private string _answer = "";

        public int Number { get; }
        public string Title { get; }
        public string TypeHint { get; }
        public bool IsText { get; }
        public bool IsMultiple { get; }
        public List<PreviewOption> Options { get; } = new List<PreviewOption>();
        public string AcceptableText { get; } = "";
        public bool IsAnswered => IsText ? !string.IsNullOrWhiteSpace(Answer) : Options.Exists(option => option.IsSelected);

        public string Answer
        {
            get => _answer;
            set
            {
                _answer = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsAnswered)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public PreviewQuestion(Question question, int number)
        {
            Number = number;
            Title = question.Text;
            IsText = question.Type == QuestionTypes.Text;
            IsMultiple = question.Type == QuestionTypes.Multiple;
            if (IsText)
            {
                TypeHint = "Введите ответ";
                AcceptableText = string.Join(", ", question.AcceptableAnswers);
                return;
            }

            TypeHint = IsMultiple ? "Выберите несколько вариантов ответа" : "Выберите один вариант ответа";
            for (int i = 0; i < question.Options.Count; i++)
            {
                Options.Add(new PreviewOption
                {
                    DisplayText = question.Options[i],
                    IsCorrect = IsMultiple ? question.CorrectAnswerIndices.Contains(i) : question.CorrectAnswerIndex == i
                });
            }
        }

        public void Select(PreviewOption selected)
        {
            if (IsMultiple)
            {
                selected.IsSelected = !selected.IsSelected;
            }
            else
            {
                foreach (PreviewOption option in Options)
                {
                    option.IsSelected = option == selected;
                }
            }
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsAnswered)));
        }
    }
}
