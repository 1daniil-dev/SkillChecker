using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using SkillChecker.Common.Models;

namespace SkillChecker.Teacher.Models
{
    public class EditorOption : INotifyPropertyChanged
    {
        private string _text = "";
        private bool _isCorrect;

        public string Text
        {
            get => _text;
            set { _text = value; OnPropertyChanged(); }
        }

        public bool IsCorrect
        {
            get => _isCorrect;
            set { _isCorrect = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public class EditorQuestion : INotifyPropertyChanged
    {
        private string _text = "";
        private string _type = QuestionTypes.Single;
        private string _acceptableText = "";
        private int _number;

        public string GroupName { get; } = Guid.NewGuid().ToString("N");

        public ObservableCollection<EditorOption> Options { get; } = new ObservableCollection<EditorOption>();

        public string Text
        {
            get => _text;
            set { _text = value; OnPropertyChanged(); OnPropertyChanged("DisplayText"); }
        }

        public string Type
        {
            get => _type;
            set
            {
                if (string.IsNullOrEmpty(value) || value == _type)
                {
                    return;
                }
                if (IsText && Options.Count == 0)
                {
                    Options.Add(new EditorOption());
                    Options.Add(new EditorOption());
                }
                _type = value;
                if (IsSingle)
                {
                    bool found = false;
                    foreach (EditorOption option in Options)
                    {
                        if (option.IsCorrect)
                        {
                            option.IsCorrect = !found;
                            found = true;
                        }
                    }
                }
                OnPropertyChanged(nameof(TypeLabel));
                OnPropertyChanged();
                OnPropertyChanged("IsText");
                OnPropertyChanged("IsOptions");
                OnPropertyChanged("IsSingle");
                OnPropertyChanged("IsMultiple");
            }
        }

        public string AcceptableText
        {
            get => _acceptableText;
            set { _acceptableText = value; OnPropertyChanged(); }
        }

        public int Number
        {
            get => _number;
            set { _number = value; OnPropertyChanged(); }
        }

        public string TypeLabel => IsText ? "Текстовый ответ" : IsMultiple ? "Несколько ответов" : "Один ответ";
        public string DisplayText => string.IsNullOrWhiteSpace(Text) ? "Новый вопрос" : Text.Trim();

        public bool IsText { get => _type == QuestionTypes.Text; }
        public bool IsOptions { get => _type != QuestionTypes.Text; }
        public bool IsSingle { get => _type == QuestionTypes.Single; }
        public bool IsMultiple { get => _type == QuestionTypes.Multiple; }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
