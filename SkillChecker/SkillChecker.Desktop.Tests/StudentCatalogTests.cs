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
            session.Student.RefreshCommand.Execute(null);
            await session.UntilAsync(() => !session.Student.Busy);
            Assert.Empty(session.Student.StatusMessage);
        }

        [Fact]
        public Task CatalogReflectsCopiedAndArchivedTests() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            await session.ConnectAsync();
            var student = session.Student;
            var library = session.Server.Library;
            library.Copy(StudentSession.TestName, "Копия");
            await RefreshAsync(session);
            Assert.Equal(2, student.TestCards.Count);
            Assert.Contains(student.TestCards, t => t.Name == "Копия");

            library.Copy("Копия", "Новый");
            library.Remove("Копия");
            await RefreshAsync(session);
            Assert.DoesNotContain("Копия", student.TestNames);
            Assert.Contains("Новый", student.TestNames);
            library.Remove(StudentSession.TestName);
            await RefreshAsync(session);
            Assert.Equal("Новый", Assert.Single(student.TestCards).Name);
            Assert.Equal("Новый", Assert.Single(student.TestNames));
        });

        [Fact]
        public Task CatalogIgnoresInvalidAndReservedFilesUntilValidTestAppears() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            var library = session.Server.Library;
            Assert.Throws<ArgumentException>(() => library.Copy(StudentSession.TestName, "schedule"));
            Assert.Throws<System.Text.Json.JsonException>(() => library.Save("Пустой", []));
            session.Server.SaveTestSettings(StudentSession.TestName, null, 20, true);
            await session.ConnectAsync();
            var first = Assert.Single(session.Student.TestCards);
            Assert.Equal(StudentSession.TestName, first.Name);
            Assert.Equal(20, first.TimeMinutes);

            library.Save("Второй", library.Read(StudentSession.TestName));
            await RefreshAsync(session);
            Assert.Equal(2, session.Student.TestCards.Count);
            var second = Assert.Single(session.Student.TestCards, t => t.Name == "Второй");
            Assert.Equal(0, second.TimeMinutes);
        });
    }
}
