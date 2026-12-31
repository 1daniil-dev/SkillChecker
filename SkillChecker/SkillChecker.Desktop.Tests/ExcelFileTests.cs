using System.IO;
using ClosedXML.Excel;
using SkillChecker.Teacher.Models;
using SkillChecker.Teacher.Services;

namespace SkillChecker.Desktop.Tests
{
    public sealed class ExcelFileTests : IDisposable
    {
        private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("SkillChecker-Excel-");
        private string Target => Path.Combine(_folder.FullName, "Результаты.xlsx");

        [Fact]
        public void CreatesResultsAndReplacesThemWithRunReport()
        {
            var results = ExcelExportService.BuildExcel([new() { StudentName = "Анна" }]);
            ExcelExportService.Save(Target, results);
            using (var book = new XLWorkbook(Target))
                Assert.Equal("Анна", book.Worksheet("Результаты").Cell(2, 1).GetString());

            var report = Assert.Single(RunReport.Build([ReportData.Session()], []));
            ExcelExportService.Save(Target, ExcelExportService.BuildRun(report));
            using var updated = new XLWorkbook(Target);
            Assert.Equal("Тестирование", updated.Worksheet(1).Name);
            Assert.Single(_folder.GetFiles());
        }

        [Fact]
        public void FailedWriteLeavesOriginalIntact()
        {
            File.WriteAllText(Target, "original");
            Assert.Throws<IOException>(() => ExportFile.Write(Target, stream =>
            {
                stream.WriteByte(42);
                throw new IOException("Недостаточно места");
            }));
            Assert.Equal("original", File.ReadAllText(Target));
            Assert.Single(_folder.GetFiles());
        }

        [Fact]
        public void LockedTargetCanBeSavedAfterUnlocking()
        {
            File.WriteAllText(Target, "original");
            byte[] data = ExcelExportService.BuildExcel([]);
            using (File.Open(Target, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var error = Record.Exception(() => ExcelExportService.Save(Target, data));
                Assert.True(error is IOException or UnauthorizedAccessException);
            }
            Assert.Equal("original", File.ReadAllText(Target));
            Assert.Single(_folder.GetFiles());
            ExcelExportService.Save(Target, data);
            Assert.Equal(data, File.ReadAllBytes(Target));
        }

        public void Dispose() => _folder.Delete(true);
    }
}
