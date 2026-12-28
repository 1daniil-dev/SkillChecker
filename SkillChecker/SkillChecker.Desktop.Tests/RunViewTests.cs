using System.Windows;
using System.Windows.Controls;
using SkillChecker.Common.Protocol;
using SkillChecker.Teacher.Models;
using SkillChecker.Teacher.Views;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public class RunViewTests
    {
        private readonly WpfThread _wpf;
        private readonly TestInfo _test = new TestInfo { Name = "Сети", QuestionCount = 5, TimeMinutes = 45 };

        public RunViewTests(WpfThread wpf) => _wpf = wpf;

        private static T Control<T>(RunView view, string name) => Assert.IsType<T>(view.FindName(name));

        private static void Save(RunView view) =>
            Control<Button>(view, "Save").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        private static void Toggle(RunView view, string name, bool value)
        {
            var box = Control<CheckBox>(view, name);
            box.IsChecked = value;
            box.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(1440)]
        public Task GroupDurationAcceptsBothLimits(int minutes) => _wpf.RunAsync(() =>
        {
            var view = new RunView(new[] { _test });
            RunOptions? saved = null;
            view.Saved += options => saved = options;
            Control<TextBox>(view, "Group").Text = "ИС";
            Control<TextBox>(view, "Minutes").Text = minutes.ToString();
            Save(view);
            Assert.Equal(minutes, saved?.Minutes);
        });

        [Theory]
        [InlineData("", "15")]
        [InlineData("  ", "15")]
        [InlineData("ИС", "")]
        [InlineData("ИС", "1.5")]
        [InlineData("ИС", "0")]
        [InlineData("ИС", "1441")]
        public Task InvalidParametersShowErrorWithoutCreatingRoom(string group, string minutes) => _wpf.RunAsync(() =>
        {
            var view = new RunView(new[] { _test });
            RunOptions? saved = null;
            view.Saved += options => saved = options;
            Control<TextBox>(view, "Group").Text = group;
            Control<TextBox>(view, "Minutes").Text = minutes;
            Save(view);

            Assert.Null(saved);
            Assert.NotEmpty(Control<TextBlock>(view, "Error").Text);
            Assert.Equal(Visibility.Collapsed, Control<TextBlock>(view, "HintText").Visibility);
        });

        [Fact]
        public Task ClosingLateEntryResetsIndividualTimerAndUpdatesHints() => _wpf.RunAsync(() =>
        {
            var view = new RunView(new[] { _test });
            Control<TextBox>(view, "Group").Text = " ИС ";
            var full = Control<CheckBox>(view, "Full");
            var hint = Control<TextBlock>(view, "FullText");
            Assert.Contains("оставшееся", hint.Text);
            Toggle(view, "Full", true);
            Assert.Contains("полную", hint.Text);
            Toggle(view, "Late", false);
            Assert.False(full.IsEnabled);
            Assert.False(full.IsChecked);
            Assert.Contains("одновременно", hint.Text);
            Assert.Contains("закрыт", Control<TextBlock>(view, "LateText").Text);
            Toggle(view, "Review", true);
            Assert.Contains("своей работы", Control<TextBlock>(view, "ReviewText").Text);
            RunOptions? saved = null;
            view.Saved += options => saved = options;
            Save(view);
            Assert.Equal(new RunOptions("Сети", "ИС", 45, AllowLate: false, ImmediateReview: true), saved);

            Toggle(view, "Late", true);
            Assert.True(full.IsEnabled);
            Assert.False(full.IsChecked);
            Assert.Contains("оставшееся", hint.Text);
        });

        [Fact]
        public Task ImportedScheduleCanBeOverriddenWithoutChangingSource() => _wpf.RunAsync(() =>
        {
            var date = DateTime.Today.AddDays(3).AddHours(12).AddMinutes(35);
            _test.StartTime = date;
            var view = new RunView(new[] { new TestInfo(), _test });
            Assert.Equal(_test, Assert.Single(Control<ComboBox>(view, "Tests").Items.Cast<TestInfo>()));
            Assert.True(Control<RadioButton>(view, "ScheduleBox").IsChecked);
            Assert.Equal(date.Date, Control<DatePicker>(view, "StartDatePicker").SelectedDate);
            var hour = Control<ComboBox>(view, "StartHour");
            var minute = Control<ComboBox>(view, "StartMinute");
            Assert.Equal(24, hour.Items.Count);
            Assert.Equal(60, minute.Items.Count);
            Assert.Equal(12, hour.SelectedIndex);
            Assert.Equal(35, minute.SelectedIndex);

            hour.SelectedIndex = 14;
            minute.SelectedIndex = 59;
            Control<TextBox>(view, "Minutes").Text = "20";
            Control<TextBox>(view, "Group").Text = "ИС";
            RunOptions? saved = null;
            view.Saved += options => saved = options;
            Save(view);
            Assert.Equal(date.Date.AddHours(14).AddMinutes(59), saved!.StartAt!.Value.LocalDateTime);
            Assert.Equal(20, saved.Minutes);
            Assert.Equal(date, _test.StartTime);
            Assert.Equal(45, _test.TimeMinutes);
        });

        [Fact]
        public Task SwitchingTestsClearsExpiredScheduleAndDefaultsUnlimitedDuration() => _wpf.RunAsync(() =>
        {
            _test.StartTime = DateTime.Today.AddDays(3);
            var expired = new TestInfo { Name = "История", QuestionCount = 2, StartTime = DateTime.Today.AddDays(-1) };
            var view = new RunView(new[] { _test, expired });
            Assert.True(Control<RadioButton>(view, "ScheduleBox").IsChecked);
            Control<ComboBox>(view, "Tests").SelectedIndex = 1;
            Assert.True(Control<RadioButton>(view, "Manual").IsChecked);
            Assert.False(Control<RadioButton>(view, "ScheduleBox").IsChecked);
            Assert.Equal("30", Control<TextBox>(view, "Minutes").Text);
        });

        [Fact]
        public Task EditingCanCancelScheduleWithoutChangingOtherRules() => _wpf.RunAsync(() =>
        {
            var previous = new RunOptions("Сети", "ИС", 10, DateTimeOffset.Now.AddDays(1), true, true, true);
            var view = new RunView(new[] { _test }, previous, editing: true);
            Assert.False(Control<StackPanel>(view, "Parameters").IsEnabled);
            Assert.False(Control<Border>(view, "Rules").IsEnabled);
            Control<RadioButton>(view, "Manual").IsChecked = true;
            RunOptions? saved = null;
            view.Saved += options => saved = options;
            Save(view);
            Assert.Equal(previous with { StartAt = null }, saved);
        });

        [Fact]
        public Task PastStartRequiresCorrectionBeforeSaving() => _wpf.RunAsync(() =>
        {
            var view = new RunView(new[] { _test });
            Control<TextBox>(view, "Group").Text = "ИС";
            Control<RadioButton>(view, "ScheduleBox").IsChecked = true;
            var date = Control<DatePicker>(view, "StartDatePicker");
            date.SelectedDate = DateTime.Today.AddDays(-1);
            RunOptions? saved = null;
            view.Saved += options => saved = options;
            Save(view);
            Assert.Null(saved);
            Assert.Contains("будущее", Control<TextBlock>(view, "Error").Text);
            date.SelectedDate = DateTime.Today.AddDays(1);
            Save(view);
            Assert.Equal(date.SelectedDate, saved!.StartAt!.Value.LocalDateTime.Date);
        });
    }
}
