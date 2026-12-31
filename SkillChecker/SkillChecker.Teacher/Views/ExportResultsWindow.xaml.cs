using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using SkillChecker.Teacher.Models;

namespace SkillChecker.Teacher.Views
{
    public partial class ExportResultsWindow : Window
    {
        public ObservableCollection<ExportGroupItem> Groups { get; } = new ObservableCollection<ExportGroupItem>();

        public ExportResultsWindow(List<ResultRow> results)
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

        public List<string> SelectedGroups
        {
            get
            {
                List<string> groups = new List<string>();
                for (int i = 0; i < Groups.Count; i++)
                {
                    if (Groups[i].IsSelected)
                    {
                        groups.Add(Groups[i].Group);
                    }
                }
                return groups;
            }
        }

        private void BuildGroups(List<ResultRow> results)
        {
            foreach (var group in results.GroupBy(row => row.Group.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                string label = group.Key.Length == 0 ? "(без группы)" : group.Key;
                int count = group.Count();
                Groups.Add(new ExportGroupItem
                {
                    Group = group.Key, Count = count, DisplayText = $"{label} ({count})"
                });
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
