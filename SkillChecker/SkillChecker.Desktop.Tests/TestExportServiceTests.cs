using System.IO;
using SkillChecker.Common.Models;
using SkillChecker.Teacher.Services;

namespace SkillChecker.Desktop.Tests
{
    public sealed class TestExportServiceTests : IDisposable
    {
        private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("SkillChecker-Export-");

        [Theory]
        [InlineData(4)]
        [InlineData(250)]
        public void CreatesAndReplacesTestWithoutExtendingFileName(int length)
        {
            string name = new string('Я', length);
            Assert.True(TestNameRules.IsValid(name));
            string path = Path.Combine(_folder.FullName, name + ".json");
            TestExportService.Save(path, "[]");
            Assert.Equal("[]", File.ReadAllText(path));

            const string json = """[{"Text":"Вопрос","Options":["Да","Нет"],"CorrectAnswerIndex":0}]""";
            TestExportService.Save(path, json);
            Assert.Equal(json, File.ReadAllText(path));
            Assert.Equal(path, Assert.Single(_folder.GetFiles()).FullName);
        }

        [Fact]
        public void LockedTargetKeepsPreviousFileAndAllowsRetry()
        {
            string path = Path.Combine(_folder.FullName, "Сети.json");
            File.WriteAllText(path, "old");
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var error = Record.Exception(() => TestExportService.Save(path, "new"));
                Assert.True(error is IOException or UnauthorizedAccessException);
            }

            Assert.Equal("old", File.ReadAllText(path));
            Assert.Single(_folder.GetFiles());
            TestExportService.Save(path, "new");
            Assert.Equal("new", File.ReadAllText(path));
        }

        public void Dispose() => _folder.Delete(true);
    }
}
