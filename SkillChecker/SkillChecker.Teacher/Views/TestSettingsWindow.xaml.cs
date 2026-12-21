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
            for (int i = 0; i < 60; i++)
            {
                string value = i.ToString("D2", CultureInfo.InvariantCulture);
                if (i < 24)
                {
                    StartHour.Items.Add(value);
                }
                StartMinute.Items.Add(value);
            }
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

            if (settings.StartTime != null)
            {
                ScheduleBox.IsChecked = true;
                StartDatePicker.SelectedDate = settings.StartTime.Value.Date;
                StartHour.SelectedIndex = settings.StartTime.Value.Hour;
                StartMinute.SelectedIndex = settings.StartTime.Value.Minute;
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

            DateTime? startTime = null;
            if (ScheduleBox.IsChecked == true)
            {
                if (StartDatePicker.SelectedDate == null)
                {
                    ErrorText.Text = "Укажите дату начала теста";
                    return;
                }
                if (StartHour.SelectedIndex < 0 || StartMinute.SelectedIndex < 0)
                {
                    ErrorText.Text = "Выберите часы и минуты начала теста";
                    return;
                }
                startTime = StartDatePicker.SelectedDate.Value.Date.AddHours(StartHour.SelectedIndex).AddMinutes(StartMinute.SelectedIndex);
            }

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
            MessageBoxResult answer = SkillChecker.Desktop.NoticeWindow.Present("Сбросить настройки теста «" + _testName + "»? Тест станет виден учащимся без расписания и ограничения времени.", "SkillChecker", MessageBoxButton.YesNo, MessageBoxImage.Warning);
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
