using System.Globalization;
using System.Windows;
using SkillChecker.Common.Models;
using SkillChecker.Teacher.ViewModels;

namespace SkillChecker.Teacher.Views
{
    public partial class TestSettingsWindow : Window
    {
        private TeacherViewModel _viewModel;
        private string _testName;

        public TestSettingsWindow(TeacherViewModel viewModel, string testName)
        {
            InitializeComponent();
            _viewModel = viewModel;
            _testName = testName;
            TestNameText.Text = testName;
            LoadSettings();
        }

        private void LoadSettings()
        {
            TestSettings? settings = _viewModel.GetTestSettingsFor(_testName);
            ResetButton.IsEnabled = settings != null;
            if (settings == null)
            {
                return;
            }

            if (settings.TimeMinutes > 0)
            {
                LimitToggle.IsChecked = true;
                LimitBox.Text = settings.TimeMinutes.ToString();
            }
            VisibleBox.IsChecked = settings.Visible;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            ErrorText.Text = "";

            DateTime? startTime = _viewModel.GetTestSettingsFor(_testName)?.StartTime;
            int minutes = 0;
            string limitText = LimitBox.Text.Trim();
            if (LimitToggle.IsChecked == true)
            {
                if (!int.TryParse(limitText, out minutes) || minutes <= 0)
                {
                    ErrorText.Text = "Введите целое число минут больше нуля";
                    return;
                }
            }

            bool visible = VisibleBox.IsChecked == true;

            _viewModel.SaveSettingsForTest(_testName, startTime, minutes, visible);
            DialogResult = true;
            Close();
        }

        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            MessageBoxResult answer = SkillChecker.Desktop.NoticeWindow.Present("Сбросить настройки теста «" + _testName + "»? Будут сброшены длительность и параметры по умолчанию.", "SkillChecker", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }
            _viewModel.RemoveSettingsForTest(_testName);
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
