using System.IO;
using ClosedXML.Excel;
using SkillChecker.Teacher.Models;
using SkillChecker.Teacher.Services;
using SkillChecker.Teacher.Views;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public sealed class ExportResultsWindowTests(WpfThread thread)
    {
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
                Assert.Equal("(без группы) (2)", window.Groups.Last().DisplayText);
            }
            finally
            {
                window.Close();
            }
        });
    }
}
