using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SkillChecker.Common.Models;
using SkillChecker.Data;

namespace SkillChecker.Tests
{
    public sealed class SqliteLibraryTests : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db");
        private readonly SqliteLibrary _library;

        public SqliteLibraryTests()
        {
            using var db = new StorageContext(_path);
            db.Database.Migrate();
            _library = new SqliteLibrary(_path);
        }

        private static List<Question> Questions() =>
        [
            new() { Text = "А", Options = ["1", "2"], CorrectAnswerIndex = 1 },
            new() { Type = QuestionTypes.Multiple, Text = "Б", Options = ["TCP", "IP", "UDP"], CorrectAnswerIndices = [2, 0] },
            new() { Type = QuestionTypes.Text, Text = "В", AcceptableAnswers = ["Минск", "Minsk"] }
        ];

        [Fact]
        public void OnlyContentChangesCreateVersions()
        {
            var questions = Questions();
            _library.Save("Сети", questions);
            var first = _library.Read("сети");
            Assert.Equal(new[] { 0, 2 }, first[1].CorrectAnswerIndices);
            Assert.Equal(questions[2].AcceptableAnswers, first[2].AcceptableAnswers);
            _library.Save("Сети", questions, new TestSettings { TimeMinutes = 45 });
            Assert.Equal(first.VersionId, _library.Read("Сети").VersionId);
            questions[0].CorrectAnswerIndex = 0;
            _library.Save("Сети", questions, expectedVersion: first.VersionId);
            Assert.Throws<InvalidOperationException>(() => _library.Save("Сети", first, expectedVersion: first.VersionId));
            _library.Remove("Сети");
            Assert.Empty(_library.Names());
            using var db = new StorageContext(_path);
            Assert.Equal(2, db.TestVersions.Count());
            var original = db.Questions.Single(q => q.TestVersionId == first.VersionId && q.Position == 0);
            Assert.Equal(1, db.QuestionOptions.Single(o => o.QuestionId == original.Id && o.IsCorrect).Position);
        }

        [Fact]
        public void FailedOptionWriteRollsBackSettingsAndQuestions()
        {
            _library.Save("Сети", Questions(), new TestSettings { TimeMinutes = 30 });
            using var db = new StorageContext(_path);
            db.Database.ExecuteSqlRaw("CREATE TRIGGER fail BEFORE INSERT ON QuestionOptions BEGIN SELECT RAISE(ABORT, 'fail'); END");
            var questions = Questions();
            questions[0].Text = "Изменение";
            Assert.Throws<DbUpdateException>(() => _library.Save("Сети", questions, new TestSettings { TimeMinutes = 10 }));
            Assert.Equal("А", _library.Read("Сети")[0].Text);
            Assert.Equal(30, _library.Settings()["Сети"].TimeMinutes);
            Assert.Single(db.TestVersions);
        }

        public void Dispose()
        {
            using var db = new StorageContext(_path);
            SqliteConnection.ClearPool((SqliteConnection)db.Database.GetDbConnection());
            File.Delete(_path);
        }
    }
}
