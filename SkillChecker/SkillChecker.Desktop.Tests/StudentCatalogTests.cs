using System.IO;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public class StudentCatalogTests
    {
        private readonly WpfThread _wpf;

        public StudentCatalogTests(WpfThread wpf) => _wpf = wpf;

        private static async Task RefreshAsync(StudentSession session)
        {
            session.Server.LoadAllTests();
            session.Student.RefreshCommand.Execute(null);
            await session.UntilAsync(() => !session.Student.Busy);
            Assert.Empty(session.Student.StatusMessage);
        }

        [Fact]
        public Task CatalogReflectsCopiedRenamedAndRemovedFiles() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            await session.ConnectAsync();
            var student = session.Student;
            var folder = session.Server.TestsFolderPath;
            var source = Path.Combine(folder, StudentSession.TestName + ".json");
            var copy = Path.Combine(folder, "Копия.json");
            var renamed = Path.Combine(folder, "Новый.json");
            File.Copy(source, copy);
            await RefreshAsync(session);
            Assert.Equal(2, student.TestCards.Count);
            Assert.Contains(student.TestCards, t => t.Name == "Копия");

            File.Move(copy, renamed);
            await RefreshAsync(session);
            Assert.DoesNotContain("Копия", student.TestNames);
            Assert.Contains("Новый", student.TestNames);
            File.Delete(source);
            await RefreshAsync(session);
            Assert.Equal("Новый", Assert.Single(student.TestCards).Name);
            Assert.Equal("Новый", Assert.Single(student.TestNames));
        });

        [Fact]
        public Task CatalogIgnoresInvalidAndReservedFilesUntilValidTestAppears() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            var folder = session.Server.TestsFolderPath;
            var source = Path.Combine(folder, StudentSession.TestName + ".json");
            File.Copy(source, Path.Combine(folder, "schedule.json"));
            File.WriteAllText(Path.Combine(folder, "Пустой.json"), "[]");
            var incomplete = Path.Combine(folder, "Второй.json");
            File.WriteAllText(incomplete, "[");
            session.Server.SaveTestSettings(StudentSession.TestName, null, 20, true);
            await session.ConnectAsync();
            var first = Assert.Single(session.Student.TestCards);
            Assert.Equal(StudentSession.TestName, first.Name);
            Assert.Equal(20, first.TimeMinutes);

            File.Copy(source, incomplete, true);
            await RefreshAsync(session);
            Assert.Equal(2, session.Student.TestCards.Count);
            var second = Assert.Single(session.Student.TestCards, t => t.Name == "Второй");
            Assert.Equal(0, second.TimeMinutes);
        });
    }
}
