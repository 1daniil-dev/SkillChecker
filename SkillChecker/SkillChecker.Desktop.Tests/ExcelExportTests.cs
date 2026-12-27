using System.IO;
using ClosedXML.Excel;
using SkillChecker.Common.Models;
using SkillChecker.Data;
using SkillChecker.Teacher.Models;
using SkillChecker.Teacher.Services;

namespace SkillChecker.Desktop.Tests
{
    public class ExcelExportTests
    {
        private readonly RunParticipant _student = new RunParticipant(Guid.NewGuid(), "Анна", "ИС");

        [Fact]
        public void RunExportDistinguishesZeroScoreFromMissingWork()
        {
            var absent = _student with { Id = Guid.NewGuid(), Name = "Иван" };
            var session = ReportData.Session(_student, absent);
            var zero = ReportData.Work(session, _student);
            var report = Assert.Single(RunReport.Build(new[] { session }, new[] { zero }));

            using var stream = new MemoryStream(ExcelExportService.BuildRun(report));
            using var book = new XLWorkbook(stream);
            var sheet = book.Worksheet("Тестирование");
            Assert.Equal(3, sheet.LastRowUsed()!.RowNumber());
            Assert.Equal("Анна", sheet.Cell(2, 1).GetString());
            Assert.Equal("Иван", sheet.Cell(3, 1).GetString());
            Assert.Equal("Сдано", sheet.Cell(2, 9).GetString());
            Assert.Equal("Нет работы", sheet.Cell(3, 9).GetString());
            foreach (int column in new[] { 5, 6, 8 })
            {
                Assert.Equal(XLDataType.Number, sheet.Cell(2, column).DataType);
                Assert.Equal(0, sheet.Cell(2, column).GetDouble());
                Assert.True(sheet.Cell(3, column).IsEmpty());
            }
            Assert.Equal(4, sheet.Cell(3, 7).GetDouble());
        }

        [Fact]
        public void RunExportCountsAnswersOfEachTypeOnceAndKeepsNumericScore()
        {
            var session = ReportData.Session(_student);
            var work = ReportData.Work(session, _student);
            work.Answers = new()
            {
                new StudentAnswer { SelectedIndex = 0 },
                new StudentAnswer { SelectedIndex = 1, SelectedIndices = new() { 1, 2 } },
                new StudentAnswer { TextAnswer = "Ответ" },
                new StudentAnswer { TextAnswer = "   " }
            };
            work.CorrectAnswers = 2;
            work.Score = 50;
            var report = Assert.Single(RunReport.Build(new[] { session }, new[] { work }));

            using var stream = new MemoryStream(ExcelExportService.BuildRun(report));
            using var book = new XLWorkbook(stream);
            var sheet = book.Worksheet(1);
            string[] headers = { "ФИО", "Группа", "Тест", "Дата", "Отвечено", "Верно", "Всего", "Балл, %", "Статус" };
            Assert.Equal(headers, sheet.Row(1).CellsUsed().Select(c => c.GetString()));
            Assert.Equal("ИС", sheet.Cell(2, 2).GetString());
            Assert.Equal("Сети", sheet.Cell(2, 3).GetString());
            Assert.Equal(session.StartedAt, sheet.Cell(2, 4).GetDateTime());
            Assert.Equal(3, sheet.Cell(2, 5).GetDouble());
            Assert.Equal(2, sheet.Cell(2, 6).GetDouble());
            Assert.Equal(4, sheet.Cell(2, 7).GetDouble());
            Assert.Equal(50, sheet.Cell(2, 8).GetDouble());
        }

        [Fact]
        public void EmptyRunExportsOnlyHeaders()
        {
            var report = Assert.Single(RunReport.Build(new[] { ReportData.Session() }, Array.Empty<ResultRow>()));
            using var stream = new MemoryStream(ExcelExportService.BuildRun(report));
            using var book = new XLWorkbook(stream);
            var sheet = book.Worksheet(1);
            Assert.Single(sheet.RowsUsed());
            Assert.Equal(9, sheet.ColumnsUsed().Count());
        }

        [Fact]
        public void GeneralExportPreservesNamesAsTextAndFractionalScoreAsNumber()
        {
            var result = new TestResult
            {
                StudentName = "=1+2", Group = "001", TestName = "История",
                Date = new DateTime(2030, 10, 25, 10, 15, 0),
                CorrectAnswers = 2, TotalQuestions = 3, Score = 66.7
            };
            using var stream = new MemoryStream(ExcelExportService.BuildExcel(new() { result }));
            using var book = new XLWorkbook(stream);
            var sheet = book.Worksheet("Результаты");
            Assert.False(sheet.Cell(2, 1).HasFormula);
            Assert.Equal(result.StudentName, sheet.Cell(2, 1).GetString());
            Assert.Equal(result.Group, sheet.Cell(2, 2).GetString());
            Assert.Equal(result.TestName, sheet.Cell(2, 3).GetString());
            Assert.Equal(result.Date.ToString("dd.MM.yyyy HH:mm"), sheet.Cell(2, 4).GetString());
            Assert.Equal(2, sheet.Cell(2, 5).GetDouble());
            Assert.Equal(3, sheet.Cell(2, 6).GetDouble());
            Assert.Equal(66.7, sheet.Cell(2, 7).GetDouble());
        }
    }
}
