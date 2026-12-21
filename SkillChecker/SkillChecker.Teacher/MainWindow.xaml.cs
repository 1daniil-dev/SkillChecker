using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SkillChecker.Teacher.Models;
using SkillChecker.Teacher.ViewModels;
using SkillChecker.Teacher.Views;

namespace SkillChecker.Teacher
{
    public partial class MainWindow : Window
    {
        private TeacherViewModel _viewModel;

        private void ShowCertificate(object sender, RoutedEventArgs e)
        {
            Desktop.NoticeWindow.Present("Сверьте этот отпечаток SHA-256 с экраном учащегося перед первым подключением.\n\n" +
                Common.Protocol.SecureChannel.Display(_viewModel.CertificateFingerprint), "Сертификат преподавателя",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }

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
        }

        private void ResultRow_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is ListViewItem item && item.DataContext is ResultRow row)
            {
                ResultsList.SelectedItem = row;
                _viewModel.SelectedResult = row;
                e.Handled = true;
            }
        }

        private void ResultsList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && ResultsList.SelectedItem is ResultRow row)
            {
                _viewModel.SelectedResult = row;
                e.Handled = true;
            }
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape && DetailsPanel.IsVisible)
            {
                _viewModel.SelectedResult = null;
                e.Handled = true;
                return;
            }
            base.OnPreviewKeyDown(e);
        }

        private void CloseDetails(object sender, RoutedEventArgs e)
        {
            _viewModel.SelectedResult = null;
        }

        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(TeacherViewModel.SelectedResult))
            {
                return;
            }

            UpdatePanels();
            if (DetailsPanel.IsVisible)
            {
                AnswerScroll.ScrollToTop();
                BackToResults.Focus();
            }
            else if (ResultsPanel.IsVisible)
            {
                ResultsList.UpdateLayout();
                if (ResultsList.SelectedIndex >= 0 && ResultsList.ItemContainerGenerator.ContainerFromIndex(ResultsList.SelectedIndex) is ListViewItem item)
                {
                    item.Focus();
                }
                else
                {
                    ResultsList.Focus();
                }
            }
        }

        private void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_viewModel != null && _viewModel.SelectedResult != null)
            {
                _viewModel.SelectedResult = null;
            }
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
            bool details = tag == "results" && _viewModel.SelectedResult != null;
            ResultsPanel.Visibility = tag == "results" && !details ? Visibility.Visible : Visibility.Collapsed;
            DetailsPanel.Visibility = details ? Visibility.Visible : Visibility.Collapsed;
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
