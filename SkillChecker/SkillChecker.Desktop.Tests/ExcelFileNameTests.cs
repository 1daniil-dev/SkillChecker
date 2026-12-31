using SkillChecker.Common.Models;
using SkillChecker.Teacher.Models;

namespace SkillChecker.Desktop.Tests
{
    public class ExcelFileNameTests
    {
        private static readonly DateTime Day = new(2026, 12, 31, 11, 25, 0);

        [Theory]
        [InlineData("123ТП", "Сети", 0, "123ТП — Сети — 31.12.2026")]
        [InlineData(" 123тп ", "Базы", 0, "123ТП — 31.12.2026")]
        [InlineData("124ТП", "Сети", 0, "Сети — 31.12.2026")]
        [InlineData("123ТП", "Сети", 1, "123ТП — Сети")]
        [InlineData("124ТП", "Базы", 1, "Результаты тестирования")]
        public void UsesOnlySharedParts(string group, string test, int days, string expected)
        {
            var name = ExcelFileName.ForSelection([
                new TestResult { Group = "123ТП", TestName = "Сети", Date = Day },
                new TestResult { Group = group, TestName = test, Date = Day.AddDays(days).AddMinutes(30) }
            ]);
            Assert.Equal(expected, name.Build());
        }

        [Fact]
        public void NameOfEmptyRunUsesRunDetails()
        {
            var run = Assert.Single(RunReport.Build([ReportData.Session()], []));
            var parts = ExcelFileName.ForRun(run);
            Assert.Equal("ИС — Сети — 25.10.2030", parts.Build());
            Assert.Equal("ИС — 25.10.2030", parts.Build(test: false));
            Assert.Equal("Сети", parts.Build(group: false, date: false));
            Assert.Equal("Результаты тестирования", parts.Build(false, false, false));
        }

        [Fact]
        public void GeneratedNameIsSafeAndKeepsDate()
        {
            var parts = new ExcelFileName("12/3", new string('Я', 250), Day);
            string name = parts.Build();
            Assert.StartsWith("12_3", name);
            Assert.EndsWith(" — 31.12.2026", name);
            Assert.Null(ExcelFileName.Error(name));
            Assert.Null(ExcelFileName.Error(new ExcelFileName("CON", null, null).Build()));
            Assert.Null(ExcelFileName.Error(new string('Я', 250)));
            Assert.NotNull(ExcelFileName.Error(new string('Я', 251)));
        }

        [Theory]
        [InlineData(" ")]
        [InlineData("а/б")]
        [InlineData("Тест:1")]
        [InlineData("ИС.")]
        [InlineData("LPT2.xls")]
        [InlineData("Ведомость.XLSX")]
        public void InvalidManualNameHasExplanation(string name) =>
            Assert.NotNull(ExcelFileName.Error(name));
    }
}
