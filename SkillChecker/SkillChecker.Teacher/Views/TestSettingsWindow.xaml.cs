using System.Windows;
using SkillChecker.Common.Models;

namespace SkillChecker.Teacher.Views
{
    public partial class TestSettingsWindow : Window
    {
        private readonly Action<TestSettings?> _apply;
        private readonly DateTime? _startTime;

        public TestSettingsWindow(string testName, TestSettings? settings, Action<TestSettings?> apply)
        {
            InitializeComponent();
            _apply = apply;
            _startTime = settings?.StartTime;
            TestNameText.Text = testName;
            ResetButton.IsEnabled = settings != null;
            if (settings == null)
            {
                return;
            }

            if (settings.TimeMinutes != 0)
            {
                LimitToggle.IsChecked = true;
                LimitBox.Text = settings.TimeMinutes.ToString();
                if (!TestSettings.IsValidLimit(settings.TimeMinutes))
                    ErrorText.Text = $"Исправьте лимит на 1–{TestSettings.MaxMinutes} минут или отключите его.";
            }
            VisibleBox.IsChecked = settings.Visible;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            ErrorText.Text = "";

            int minutes = 0;
            string limitText = LimitBox.Text.Trim();
            if (LimitToggle.IsChecked == true)
            {
                if (!int.TryParse(limitText, out minutes) || !TestSettings.IsValidLimit(minutes))
                {
                    ErrorText.Text = $"Введите целое число минут от 1 до {TestSettings.MaxMinutes}.";
                    LimitBox.Focus();
                    return;
                }
            }

            bool visible = VisibleBox.IsChecked == true;

            Apply(new TestSettings { StartTime = _startTime, TimeMinutes = minutes, Visible = visible });
        }

        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            MessageBoxResult answer = SkillChecker.Desktop.NoticeWindow.Present("Сбросить настройки теста «" + TestNameText.Text + "»? Будут сброшены длительность и параметры по умолчанию.", "SkillChecker", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }
            Apply(null);
        }

        private void Apply(TestSettings? settings)
        {
            try
            {
                _apply(settings);
                DialogResult = true;
            }
            catch (Exception ex)
            {
                ErrorText.Text = "Не удалось сохранить настройки. " + ex.Message;
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
