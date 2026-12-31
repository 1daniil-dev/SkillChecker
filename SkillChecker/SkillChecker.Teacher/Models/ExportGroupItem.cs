using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SkillChecker.Teacher.Models
{
    public class ExportGroupItem : INotifyPropertyChanged
    {
        private bool _isSelected = true;

        public string Group { get; set; } = "";
        public string DisplayText => Group.Length == 0 ? "(без группы)" : Group;
        public int Count { get; set; }
        public string CountText => FormatCount(Count, "работа", "работы", "работ");

        public static string FormatCount(int count, string one, string few, string many)
        {
            string word = count % 100 is >= 11 and <= 14 ? many : (count % 10) switch
            {
                1 => one,
                2 or 3 or 4 => few,
                _ => many
            };
            return $"{count} {word}";
        }

        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
