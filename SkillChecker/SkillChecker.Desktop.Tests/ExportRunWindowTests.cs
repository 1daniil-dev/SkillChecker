using System.Windows;
using System.Windows.Controls;
using SkillChecker.Data;
using SkillChecker.Teacher.Models;
using SkillChecker.Teacher.Views;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public sealed class ExportRunWindowTests(WpfThread thread)
    {
        [Theory]
        [InlineData("Light")]
        [InlineData("Dark")]
        public Task UsesRunDateAndIncludesStudentsWithoutWork(string theme) => thread.RunAsync(() =>
        {
            var resources = Application.Current.Resources.MergedDictionaries;
            var original = resources[0];
            ExportRunWindow? window = null;
            try
            {
                var uri = new Uri("/SkillChecker.Teacher;component/Desktop/" + theme + ".xaml", UriKind.Relative);
                resources[0] = new ResourceDictionary { Source = uri };
                var session = ReportData.Session(new RunParticipant(Guid.NewGuid(), "Анна", "ИС"));
                var report = Assert.Single(RunReport.Build([session], []));
                window = new ExportRunWindow(report) { ShowActivated = false };
                window.Show();
                window.UpdateLayout();

                Assert.Equal("ИС — Сети — 25.10.2030.xlsx", window.FileName);
                Assert.Contains("1 участник", ((TextBlock)window.FindName("RunInfo")).Text);
                Assert.Equal(0, ((ScrollViewer)window.Content).ScrollableHeight);
                var editor = (ExcelNameEditor)window.FindName("NameEditor");
                var export = (Button)window.FindName("ExportButton");
                ((CheckBox)editor.FindName("TestPart")).IsChecked = false;
                Assert.Equal("ИС — 25.10.2030.xlsx", window.FileName);
                var input = (TextBox)editor.FindName("Input");
                input.Text = "";
                Assert.False(export.IsEnabled);
                input.Text = "Ведомость";
                Assert.True(export.IsEnabled);
                Assert.Equal("Ведомость.xlsx", window.FileName);
            }
            finally
            {
                window?.Close();
                resources[0] = original;
            }
        });
    }
}
