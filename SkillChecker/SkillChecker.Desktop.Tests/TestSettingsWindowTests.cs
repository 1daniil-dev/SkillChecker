using System.Windows;
using System.Windows.Controls;
using SkillChecker.Common.Models;
using SkillChecker.Teacher.Views;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public class TestSettingsWindowTests
    {
        private readonly WpfThread _wpf;

        public TestSettingsWindowTests(WpfThread wpf) => _wpf = wpf;

        private static void Save(Window window) =>
            Assert.IsType<Button>(window.FindName("SaveButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        [Theory]
        [InlineData("Light", "0")]
        [InlineData("Dark", "1441")]
        [InlineData("Light", "1.5")]
        [InlineData("Dark", "")]
        public Task InvalidLimitKeepsSettingsOpen(string theme, string value) => _wpf.RunAsync(() =>
        {
            using var palette = ExitDialog.UseTheme(theme);
            var previous = new TestSettings { TimeMinutes = 1441 };
            bool applied = false;
            var window = new TestSettingsWindow("Сети", previous, _ => applied = true)
            {
                Width = 490, Height = 400, ShowInTaskbar = false
            };
            try
            {
                window.Show();
                var error = Assert.IsType<TextBlock>(window.FindName("ErrorText"));
                Assert.Contains("1440", error.Text);
                var input = Assert.IsType<TextBox>(window.FindName("LimitBox"));
                Assert.Equal("1441", input.Text);
                input.Text = value;
                Save(window);
                window.UpdateLayout();
                Assert.False(applied);
                Assert.True(error.IsVisible);
                Assert.Contains("от 1 до 1440", error.Text);
                Assert.Equal(1441, previous.TimeMinutes);
            }
            finally { window.Close(); }
        });

        [Theory]
        [InlineData(false, "1441", 0)]
        [InlineData(true, "1", 1)]
        [InlineData(true, "1440", 1440)]
        public Task ChangingLimitPreservesOtherSettings(bool enabled, string value, int minutes) => _wpf.RunAsync(() =>
        {
            var previous = new TestSettings { StartTime = DateTime.Today.AddDays(1), Visible = false, TimeMinutes = 30 };
            TestSettings? saved = null;
            var window = new TestSettingsWindow("Сети", previous, settings => saved = settings);
            window.ContentRendered += (_, _) =>
            {
                Assert.IsType<CheckBox>(window.FindName("LimitToggle")).IsChecked = enabled;
                Assert.IsType<TextBox>(window.FindName("LimitBox")).Text = value;
                Save(window);
                if (window.IsVisible) window.Close();
            };
            Assert.True(window.ShowDialog());
            Assert.NotNull(saved);
            Assert.Equal(minutes, saved.TimeMinutes);
            Assert.Equal(previous.StartTime, saved.StartTime);
            Assert.False(saved.Visible);
        });
    }
}
