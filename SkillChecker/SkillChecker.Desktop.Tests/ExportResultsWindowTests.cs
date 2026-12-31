using System.IO;
using System.Windows;
using System.Windows.Controls;
using ClosedXML.Excel;
using SkillChecker.Teacher.Models;
using SkillChecker.Teacher.Services;
using SkillChecker.Teacher.Views;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public sealed class ExportResultsWindowTests(WpfThread thread)
    {
        [Theory]
        [InlineData("Light")]
        [InlineData("Dark")]
        public Task NameFollowsSelectionUntilEditedManually(string theme) => thread.RunAsync(() =>
        {
            var dictionaries = Application.Current.Resources.MergedDictionaries;
            var original = dictionaries[0];
            var day = new DateTime(2026, 12, 31);
            ExportResultsWindow? window = null;
            try
            {
                var uri = new Uri("/SkillChecker.Teacher;component/Desktop/" + theme + ".xaml", UriKind.Relative);
                dictionaries[0] = new ResourceDictionary { Source = uri };
                window = new ExportResultsWindow([
                    new() { Group = "123ТП", TestName = "Сети", Date = day },
                    new() { Group = "124ТП", TestName = "Сети", Date = day }
                ]) { Width = 490, Height = 480, ShowActivated = false };
                window.Show();
                window.UpdateLayout();
                var editor = (ExcelNameEditor)window.FindName("NameEditor");
                var group = (CheckBox)editor.FindName("GroupPart");
                var date = (CheckBox)editor.FindName("DatePart");
                var input = (TextBox)editor.FindName("Input");
                var export = (Button)window.FindName("ExportButton");
                Assert.False(group.IsEnabled);
                Assert.Equal("Сети — 31.12.2026.xlsx", window.FileName);
                window.Groups[1].IsSelected = false;
                Assert.True(group.IsEnabled);
                Assert.Equal("123ТП — Сети — 31.12.2026.xlsx", window.FileName);
                date.IsChecked = false;
                Assert.Equal("123ТП — Сети.xlsx", window.FileName);

                input.Text = "Ошибка?";
                Assert.False(export.IsEnabled);
                input.Text = "Моя работа";
                window.Groups[0].IsSelected = false;
                Assert.False(export.IsEnabled);
                window.Groups[1].IsSelected = true;
                Assert.True(export.IsEnabled);
                Assert.Equal("Моя работа.xlsx", window.FileName);
                ((Button)editor.FindName("Restore")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal("124ТП — Сети — 31.12.2026.xlsx", window.FileName);
            }
            finally
            {
                window?.Close();
                dictionaries[0] = original;
            }
        });

        [Fact]
        public Task EmptySelectionCannotBeExported() => thread.RunAsync(() =>
        {
            var window = new ExportResultsWindow([]);
            try
            {
                Assert.False(((Button)window.FindName("ExportButton")).IsEnabled);
                Assert.Equal(Visibility.Visible, ((TextBlock)window.FindName("Empty")).Visibility);
            }
            finally
            {
                window.Close();
            }
        });

        [Fact]
        public Task ExportKeepsOriginalSelectionWhenAnotherStudentSubmits() => thread.RunAsync(() =>
        {
            var rows = new List<ResultRow>
            {
                new() { StudentName = "Анна", Group = " ИС-31 ", Score = 50 },
                new() { StudentName = "Анна", Group = "ис-31", Score = 80 },
                new() { StudentName = "Иван", Group = "ИС-310" }
            };
            var window = new ExportResultsWindow(rows);
            try
            {
                window.Groups[1].IsSelected = false;
                rows.Add(new ResultRow { StudentName = "Олег", Group = "ИС-31" });
                using var stream = new MemoryStream(ExcelExportService.BuildExcel(window.SelectedResults()));
                using var book = new XLWorkbook(stream);
                var sheet = book.Worksheet(1);
                Assert.Equal(3, sheet.LastRowUsed()!.RowNumber());
                Assert.Equal("ИС-31", sheet.Cell(2, 2).GetString());
                Assert.Equal("ИС-31", sheet.Cell(3, 2).GetString());
                Assert.Equal(50, sheet.Cell(2, 7).GetDouble());
                Assert.Equal(80, sheet.Cell(3, 7).GetDouble());
                window.Groups[0].IsSelected = false;
                Assert.Empty(window.SelectedResults());
            }
            finally
            {
                window.Close();
            }
        });

        [Fact]
        public Task GroupsIgnoreCaseAndOuterSpacesButKeepDistinctNames() => thread.RunAsync(() =>
        {
            var window = new ExportResultsWindow([
                new() { Group = " ИС-31 " }, new() { Group = "ис-31" }, new() { Group = "ИС-31" },
                new() { Group = "ИС-310" }, new() { Group = "ИС31" }, new() { Group = " " }, new() { Group = "" }
            ]);
            try
            {
                Assert.Equal(new[] { "ИС-31", "ИС-310", "ИС31", "" }, window.SelectedGroups);
                Assert.Equal(new[] { 3, 1, 1, 2 }, window.Groups.Select(group => group.Count));
                Assert.Equal("(без группы)", window.Groups.Last().DisplayText);
                Assert.Equal("2 работы", window.Groups.Last().CountText);
            }
            finally
            {
                window.Close();
            }
        });
    }
}
