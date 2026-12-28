using System.Windows;
using System.Windows.Controls;
using SkillChecker.Common.Models;
using SkillChecker.Common.Protocol;
using SkillChecker.Teacher.Models;

namespace SkillChecker.Teacher.Views
{
    public partial class RunView : UserControl
    {
        public event Action? Cancelled;
        public event Action<RunOptions>? Saved;
        private readonly RunOptions? _previous;
        private readonly bool _editing;

        public RunView(IEnumerable<TestInfo> tests, RunOptions? previous = null, bool editing = false)
        {
            InitializeComponent();
            _previous = previous;
            _editing = editing;
            for (int i = 0; i < 60; i++)
            {
                if (i < 24) StartHour.Items.Add(i.ToString("00"));
                StartMinute.Items.Add(i.ToString("00"));
            }
            Tests.ItemsSource = tests.Where(t => t.QuestionCount > 0).ToList();
            Reset(this, new RoutedEventArgs());
        }

        private void Cancel(object sender, RoutedEventArgs e) => Cancelled?.Invoke();

        private void Reset(object sender, RoutedEventArgs e)
        {
            var previous = _previous;
            bool editing = _editing;
            Error.Text = "";
            HintText.Visibility = Visibility.Visible;
            Tests.SelectedIndex = -1;
            Tests.SelectedIndex = 0;
            Group.Text = "";
            Late.IsChecked = previous?.AllowLate ?? true;
            Full.IsChecked = previous?.Individual ?? false;
            Review.IsChecked = previous?.ImmediateReview ?? false;
            if (previous != null)
            {
                Tests.SelectedItem = Tests.Items.Cast<TestInfo>().FirstOrDefault(t => t.Name == previous.Test);
                Group.Text = previous.Group;
                Minutes.Text = previous.Minutes.ToString();
                SetTime(editing ? previous.StartAt?.LocalDateTime : null);
            }
            if (editing)
            {
                Heading.Text = "Изменить время начала";
                Save.Content = "Сохранить";
                Parameters.IsEnabled = Rules.IsEnabled = false;

            }
            UpdateRules();
        }

        public event Action<string>? PreviewRequested;

        private void PreviewTest(object sender, RoutedEventArgs e)
        {
            if (Tests.SelectedItem is TestInfo test) PreviewRequested?.Invoke(test.Name);
        }

        private void ChangeMinutes(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(Minutes.Text, out int limit)) limit = 30;
            int delta = ((Button)sender).Tag?.ToString() == "1" ? 1 : -1;
            int current = Math.Clamp(limit, 1, TestSettings.MaxMinutes);
            Minutes.Text = Math.Clamp(current + delta, 1, TestSettings.MaxMinutes).ToString();
        }

        private void Pick(object sender, SelectionChangedEventArgs e)
        {
            if (Tests.SelectedItem is not TestInfo test) return;
            Minutes.Text = test.TimeMinutes > 0 ? test.TimeMinutes.ToString() : "30";
            SetTime(test.StartTime);
        }

        private void SetTime(DateTime? time)
        {
            bool scheduled = time > DateTime.Now;
            var date = scheduled ? time!.Value : DateTime.Now.AddMinutes(5);
            Manual.IsChecked = !scheduled;
            ScheduleBox.IsChecked = scheduled;
            StartDatePicker.SelectedDate = date.Date;
            StartHour.SelectedIndex = date.Hour;
            StartMinute.SelectedIndex = date.Minute;
        }

        private void RulesChanged(object sender, RoutedEventArgs e) => UpdateRules();

        private void UpdateRules()
        {
            Full.IsEnabled = Late.IsChecked == true;
            if (!Full.IsEnabled) Full.IsChecked = false;
            LateText.Text = Full.IsEnabled ? "Опоздавшие смогут присоединиться до окончания общего времени." : "После старта вход будет закрыт.";
            FullText.Text = Full.IsChecked == true ? "Каждый получает полную длительность с момента входа." :
                Full.IsEnabled ? "Опоздавшие получат только оставшееся время." : "Все участники закончат одновременно.";
            ReviewText.Text = Review.IsChecked == true ? "Разбор откроется после сдачи своей работы." :
                "Разбор откроется после завершения тестирования для всей группы.";
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            HintText.Visibility = Visibility.Collapsed;
            RunOptions options;
            DateTimeOffset? start = null;
            if (ScheduleBox.IsChecked == true)
            {
                if (StartDatePicker.SelectedDate == null || StartHour.SelectedIndex < 0 || StartMinute.SelectedIndex < 0)
                {
                    Error.Text = "Выберите дату и время."; return;
                }
                start = StartDatePicker.SelectedDate.Value.Date.AddHours(StartHour.SelectedIndex).AddMinutes(StartMinute.SelectedIndex);
                if (start <= DateTimeOffset.Now) { Error.Text = "Укажите будущее время."; return; }
            }
            if (_editing && _previous != null) options = _previous with { StartAt = start };
            else
            {
                if (Tests.SelectedItem is not TestInfo test || string.IsNullOrWhiteSpace(Group.Text) ||
                    !int.TryParse(Minutes.Text, out int limit) || !TestSettings.IsValidLimit(limit))
                {
                    Error.Text = $"Выберите тест, укажите группу и длительность от 1 до {TestSettings.MaxMinutes} минут."; return;
                }
                options = new RunOptions(test.Name, Group.Text.Trim(), limit, start, Late.IsChecked == true,
                    Full.IsChecked == true, Review.IsChecked == true);
            }
            Saved?.Invoke(options);
        }
    }
}
