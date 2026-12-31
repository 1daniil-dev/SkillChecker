using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SkillChecker.Teacher.Models;
using SkillChecker.Teacher.Services;
using SkillChecker.Teacher.ViewModels;
using SkillChecker.Teacher.Views;

namespace SkillChecker.Teacher
{
    public partial class MainWindow : Window
    {
        private TeacherViewModel _viewModel;

        private void ToggleLessonCode(object sender, RoutedEventArgs e)
        {
            _viewModel.ToggleLessonCode();
        }

        private void ToggleTheme(object sender, RoutedEventArgs e)
        {
            Desktop.Theme.Toggle();
        }

        public MainWindow()
        {
            InitializeComponent();
            Width = Math.Min(Width, SystemParameters.WorkArea.Width);
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);
            _viewModel = new TeacherViewModel();
            DataContext = _viewModel;
            _viewModel.OpenEditorRequested += OpenEditor;
            _viewModel.OpenSettingsRequested += OpenSettings;
            _viewModel.OpenPreviewRequested += OpenPreview;
            _viewModel.OpenExportRequested += OpenExport;
            _viewModel.PropertyChanged += ViewModel_PropertyChanged;
            NavList.SizeChanged += (_, _) => NavList.Tag = NavList.ActualWidth < 575 ? "compact" : "";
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
            if (e.Key == Key.Escape && SessionEditor.IsVisible)
            {
                CloseEditor();
                e.Handled = true;
                return;
            }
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
            if (e.PropertyName == nameof(TeacherViewModel.WaitingVisible) && SessionEditor.Content is RunView &&
                _viewModel.RunningVisible == Visibility.Visible)
                CloseEditor();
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

            bool details = (tag == "results" || tag == "overview") && _viewModel.SelectedResult != null;
            if (tag != "overview") SessionEditor.Content = null;
            SessionEditor.Visibility = SessionEditor.Content == null ? Visibility.Collapsed : Visibility.Visible;
            OverviewPanel.Visibility = tag == "overview" && !details && SessionEditor.Content == null ? Visibility.Visible : Visibility.Collapsed;
            MonitorPanel.Visibility = tag == "monitor" ? Visibility.Visible : Visibility.Collapsed;
            TestsPanel.Visibility = tag == "tests" ? Visibility.Visible : Visibility.Collapsed;

            ResultsPanel.Visibility = tag == "results" && !details ? Visibility.Visible : Visibility.Collapsed;
            DetailsPanel.Visibility = details ? Visibility.Visible : Visibility.Collapsed;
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
            TestEditorWindow window = new TestEditorWindow(_viewModel.Library, testName);
            window.Owner = this;
            window.ShowDialog();
            _viewModel.RefreshAfterEditor();
        }

        private void OpenSettings(string testName)
        {
            var window = new TestSettingsWindow(testName, _viewModel.GetTestSettingsFor(testName), settings =>
            {
                if (settings == null) _viewModel.RemoveSettingsForTest(testName);
                else _viewModel.SaveSettingsForTest(testName, settings.StartTime, settings.TimeMinutes, settings.Visible);
            });
            window.Owner = this;
            window.ShowDialog();
        }

        private void OpenPreview(string testName)
        {
            TestPreviewWindow window = new TestPreviewWindow(_viewModel.Library, testName);
            window.Owner = this;
            window.ShowDialog();
        }

        private void OpenExport()
        {
            ExportResultsWindow window = new ExportResultsWindow(_viewModel.Results);
            window.Owner = this;
            if (window.ShowDialog() == true)
            {
                var results = window.SelectedResults();
                string name = ExcelFileName.ForSelection(results).Build();
                ExcelExportDialog.Save(this, name + ".xlsx", () => ExcelExportService.BuildExcel(results));
            }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (!e.Cancel && !ServerExitDialog.Confirm(_viewModel.GetShutdownStatus))
                e.Cancel = true;
        }

        protected override void OnClosed(EventArgs e)
        {
            _viewModel.Stop();
            base.OnClosed(e);
        }
    }
}
