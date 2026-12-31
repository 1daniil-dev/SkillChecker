using System.Windows;
using System.Windows.Controls;
using SkillChecker.Teacher.Views;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public sealed class TestExchangeWindowTests(WpfThread thread)
    {
        [Theory]
        [InlineData("Light")]
        [InlineData("Dark")]
        public Task OpensBothDialogsWithLongNamesAndSafeDefaults(string theme) => thread.RunAsync(() =>
        {
            var resources = Application.Current.Resources.MergedDictionaries;
            var original = resources[0];
            try
            {
                var uri = new Uri("/SkillChecker.Teacher;component/Desktop/" + theme + ".xaml", UriKind.Relative);
                resources[0] = new ResourceDictionary { Source = uri };
                string name = new string('Я', 250);
                var import = new ImportTestWindow(name);
                CheckLayout(import);
                Assert.False(import.CreateCopy);
                var export = new ExportTestWindow(name, 20);
                CheckLayout(export);
                Assert.True(((CheckBox)export.FindName("Duration")).IsChecked);
                Assert.False(((CheckBox)export.FindName("Start")).IsChecked);
                Assert.False(((CheckBox)export.FindName("Access")).IsChecked);
            }
            finally
            {
                resources[0] = original;
            }
        });

        private static void CheckLayout(Window window)
        {
            try
            {
                window.ShowInTaskbar = false;
                window.ShowActivated = false;
                window.Show();
                window.UpdateLayout();
                Assert.InRange(window.ActualWidth, 350, 520);
                Assert.InRange(window.ActualHeight, 100, 490);
                Assert.Equal(0, ((ScrollViewer)window.Content).ScrollableWidth);
            }
            finally
            {
                window.Close();
            }
        }
    }
}
