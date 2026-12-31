using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using SkillChecker.Common.Models;
using SkillChecker.Teacher.Models;

namespace SkillChecker.Teacher.Views
{
    public partial class ExportResultsWindow : Window
    {
        public ObservableCollection<ExportGroupItem> Groups { get; } = new ObservableCollection<ExportGroupItem>();

        private readonly List<TestResult> _rows = [];
        private bool _changingAll;
        public string FileName => NameEditor.FileName;

        public ExportResultsWindow(IEnumerable<ResultRow> results)
        {
            InitializeComponent();
            MaxHeight = SystemParameters.WorkArea.Height;
            GroupsList.ItemsSource = Groups;
            BuildGroups(results);
            Empty.Visibility = Groups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            NameEditor.ValidityChanged += UpdateButton;
            for (int i = 0; i < Groups.Count; i++)
            {
                Groups[i].PropertyChanged += Item_PropertyChanged;
            }
            UpdateCount();
        }

        public List<string> SelectedGroups => Groups.Where(g => g.IsSelected).Select(g => g.Group).ToList();

        public List<TestResult> SelectedResults()
        {
            var selected = SelectedGroups.ToHashSet(StringComparer.OrdinalIgnoreCase);
            return _rows.Where(row => selected.Contains(row.Group)).ToList();
        }

        private void BuildGroups(IEnumerable<ResultRow> results)
        {
            // Состав и порядок выгрузки фиксируются при открытии окна, даже если продолжается сдача.
            var groups = new Dictionary<string, ExportGroupItem>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in results)
            {
                string key = row.Group.Trim();
                if (!groups.TryGetValue(key, out var item))
                {
                    item = new ExportGroupItem { Group = key };
                    groups.Add(key, item);
                    Groups.Add(item);
                }
                item.Count++;
                _rows.Add(new TestResult
                {
                    StudentName = row.StudentName, Group = item.Group, TestName = row.TestName,
                    Date = row.Date, Score = row.Score, CorrectAnswers = row.CorrectAnswers,
                    TotalQuestions = row.TotalQuestions
                });
            }
        }

        private void Item_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (!_changingAll && e.PropertyName == nameof(ExportGroupItem.IsSelected)) UpdateCount();
        }

        private void UpdateCount()
        {
            var rows = SelectedResults();
            int count = Groups.Count(group => group.IsSelected);
            NameEditor.IsEnabled = count > 0;
            NameEditor.SetParts(ExcelFileName.ForSelection(rows));
            CountText.Text = ExportGroupItem.FormatCount(count, "группа", "группы", "групп") + " · " +
                ExportGroupItem.FormatCount(rows.Count, "работа", "работы", "работ");
            UpdateButton();
        }

        private void UpdateButton() => ExportButton.IsEnabled = NameEditor.IsEnabled && NameEditor.IsValid;

        private void SelectAll_Click(object sender, RoutedEventArgs e) => SelectAll(true);
        private void DeselectAll_Click(object sender, RoutedEventArgs e) => SelectAll(false);

        private void SelectAll(bool selected)
        {
            _changingAll = true;
            foreach (var group in Groups) group.IsSelected = selected;
            _changingAll = false;
            UpdateCount();
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            if (ExportButton.IsEnabled) DialogResult = true;
        }
    }
}
