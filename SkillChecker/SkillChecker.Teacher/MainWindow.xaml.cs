using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using SkillChecker.Teacher.Models;
using SkillChecker.Teacher.ViewModels;
using SkillChecker.Teacher.Views;

namespace SkillChecker.Teacher
{
    public partial class MainWindow : Window
    {
        private TeacherViewModel _viewModel;
        private GridLength _detailsHeight = new GridLength(2, GridUnitType.Star);

        private void ToggleTheme(object sender, RoutedEventArgs e)
        {
            Desktop.Theme.Toggle();
        }

        public MainWindow()
        {
            InitializeComponent();
            _viewModel = new TeacherViewModel();
            DataContext = _viewModel;
            _viewModel.OpenEditorRequested += OpenEditor;
            _viewModel.OpenSettingsRequested += OpenSettings;
            _viewModel.OpenPreviewRequested += OpenPreview;
            _viewModel.OpenExportRequested += OpenExport;
            _viewModel.PropertyChanged += ViewModel_PropertyChanged;
            NavList.SelectedIndex = 0;
            UpdatePanels();
            UpdateDetailsVisibility();
            SizeChanged += (_, _) => UpdateStatsVisibility();
        }

        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "SelectedResult")
            {
                UpdateDetailsVisibility();
            }
        }

        private void CloseDetails(object sender, RoutedEventArgs e)
        {
            ResultsList.SelectedIndex = -1;
        }

        private void UpdateStatsVisibility()
        {
            ResultStats.Visibility = ActualHeight < 710 && _viewModel.SelectedResult != null ? Visibility.Collapsed : Visibility.Visible;
        }

        private void UpdateDetailsVisibility()
        {
            UpdateStatsVisibility();
            bool hasSelection = _viewModel.SelectedResult != null;
            if (hasSelection)
            {
                if (DetailsRow.Height.Value == 0)
                {
                    DetailsRow.Height = _detailsHeight;
                }
                DetailsPanel.Visibility = Visibility.Visible;
                DetailsSplitter.Visibility = Visibility.Visible;
            }
            else
            {
                if (DetailsRow.Height.Value > 0)
                {
                    _detailsHeight = DetailsRow.Height;
                }
                DetailsRow.Height = new GridLength(0);
                DetailsPanel.Visibility = Visibility.Collapsed;
                DetailsSplitter.Visibility = Visibility.Collapsed;
            }
        }

        private void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdatePanels();
        }

        private void UpdatePanels()
        {
            ListBoxItem? item = NavList.SelectedItem as ListBoxItem;
            string tag = item != null ? (item.Tag as string ?? "") : "";

            OverviewPanel.Visibility = tag == "overview" ? Visibility.Visible : Visibility.Collapsed;
            Sidebar.Visibility = OverviewPanel.Visibility;
            HeaderBrand.Visibility = tag == "overview" ? Visibility.Collapsed : Visibility.Visible;
            AllResults.Visibility = OverviewPanel.Visibility;
            HeaderActions.Visibility = HeaderBrand.Visibility;
            TestsPanel.Visibility = tag == "tests" ? Visibility.Visible : Visibility.Collapsed;
            ResultsPanel.Visibility = tag == "results" ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OpenOverviewTest(object sender, RoutedEventArgs e)
        {
            if (_viewModel.OverviewTest != null) OpenPreview(_viewModel.OverviewTest.Name);
        }

        private void ChooseTest(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.DataContext is TestInfo test)
            {
                _viewModel.ShowTestOverview(test);
                TestPicker.IsOpen = false;
                NavList.SelectedIndex = 0;
            }
        }

        private void ShowTestList(object sender, RoutedEventArgs e)
        {
            TestPicker.IsOpen = false;
            NavList.SelectedItem = TestsTab;
        }

        private void ShowResults(object sender, RoutedEventArgs e)
        {
            _viewModel.SearchText = "";
            NavList.SelectedItem = ResultsTab;
        }

        private void ClearTestSearch(object sender, RoutedEventArgs e)
        {
            _viewModel.TestSearch = "";
            TestSearchBox.Focus();
        }

        private void ShowTestActions(object sender, RoutedEventArgs e)
        {
            if (sender is Button button)
            {
                button.ContextMenu.PlacementTarget = button;
                button.ContextMenu.IsOpen = true;
            }
        }

        private void OpenEditor(string? testName)
        {
            TestEditorWindow window = new TestEditorWindow(_viewModel.TestsFolderPath, testName);
            window.Owner = this;
            window.ShowDialog();
            _viewModel.RefreshAfterEditor();
        }

        private void OpenSettings(string testName)
        {
            TestSettingsWindow window = new TestSettingsWindow(_viewModel, testName);
            window.Owner = this;
            window.ShowDialog();
        }

        private void OpenPreview(string testName)
        {
            TestPreviewWindow window = new TestPreviewWindow(_viewModel.TestsFolderPath, testName);
            window.Owner = this;
            window.ShowDialog();
        }

        private void OpenExport()
        {
            List<ResultRow> rows = new List<ResultRow>(_viewModel.Results);
            ExportResultsWindow window = new ExportResultsWindow(rows);
            window.Owner = this;
            if (window.ShowDialog() == true)
            {
                _viewModel.ExportResultsToFile(window.SelectedGroups);
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _viewModel.Stop();
            base.OnClosed(e);
        }
    }
}
