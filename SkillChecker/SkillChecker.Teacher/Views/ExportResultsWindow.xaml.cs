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

        public ExportResultsWindow(IEnumerable<ResultRow> results)
        {
            InitializeComponent();
            GroupsList.ItemsSource = Groups;
            BuildGroups(results);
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
            foreach (var item in Groups)
            {
                string label = item.Group.Length == 0 ? "(без группы)" : item.Group;
                item.DisplayText = $"{label} ({item.Count})";
            }
        }

        private void Item_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "IsSelected")
            {
                UpdateCount();
            }
        }

        private void UpdateCount()
        {
            int selectedGroups = 0;
            int selectedResults = 0;
            for (int i = 0; i < Groups.Count; i++)
            {
                if (Groups[i].IsSelected)
                {
                    selectedGroups++;
                    selectedResults += Groups[i].Count;
                }
            }
            ExportButton.IsEnabled = selectedGroups > 0;
            CountText.Text = "Выбрано групп: " + selectedGroups + " · результатов: " + selectedResults;
        }

        private void SelectAll_Click(object sender, RoutedEventArgs e)
        {
            for (int i = 0; i < Groups.Count; i++)
            {
                Groups[i].IsSelected = true;
            }
        }

        private void DeselectAll_Click(object sender, RoutedEventArgs e)
        {
            for (int i = 0; i < Groups.Count; i++)
            {
                Groups[i].IsSelected = false;
            }
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedGroups.Count == 0)
            {
                return;
            }
            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
