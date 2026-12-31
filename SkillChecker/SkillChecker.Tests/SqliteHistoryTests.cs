using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SkillChecker.Common.Models;
using SkillChecker.Common.Protocol;
using SkillChecker.Data;

namespace SkillChecker.Tests
{
    public sealed class SqliteHistoryTests : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db");
        private readonly SqliteLibrary _library;
        private readonly WorkStore _works;
        private readonly RunStore _runs;
        private readonly int _version;

        public SqliteHistoryTests()
        {
            using var db = new StorageContext(_path);
            db.Database.Migrate();
            _works = new WorkStore(_path);
            _runs = new RunStore(_path);
            _library = new SqliteLibrary(_path);
            _library.Save("Сети", [new Question { Text = "Вопрос", Options = ["Да", "Нет"], CorrectAnswerIndex = 0 }]);
            _version = _library.Read("Сети").VersionId;
        }

        private TestResult Work(Guid? run = null, Guid? participant = null) => new()
        {
            RunId = run, ParticipantId = participant, StudentName = "Анна", Group = "ИС", TestName = "Сети",
            TotalQuestions = 1, CorrectAnswers = 1, Score = 100, SubmissionFingerprint = "повтор",
            Answers = [new StudentAnswer { SelectedIndex = 0, IsCorrect = true }]
        };

        [Fact]
        public void TwoRunsKeepSeparateRostersWithoutAnySubmittedWork()
        {
            var first = Guid.NewGuid();
            var second = Guid.NewGuid();
            var start = DateTime.UtcNow;
            var details = new RunDetails(new RunOptions("Сети", "ИС", 15), 1, []);
            _runs.Save(first, _version, start, details);
            _runs.Save(second, _version, start.AddMinutes(2), details);
            details.Participants.Add(new RunParticipant(Guid.NewGuid(), "Анна", "ИС"));
            details.Participants.Add(new RunParticipant(Guid.NewGuid(), "Анна", "ИС"));
            _runs.Save(first, _version, start.AddDays(1), details);
            var rows = _runs.All();
            Assert.Equal(2, rows.Count);
            var row = rows.Single(r => r.Id == first);
            Assert.Equal(start, row.StartedAt);
            Assert.Equal(details.Participants, RunStore.Details(row).Participants);
            Assert.Empty(rows.Single(r => r.Id == second).Participants);
        }

        [Theory]
        [InlineData("test", 25)]
        [InlineData("work", 24)]
        [InlineData("run", 0)]
        public void DeletionOnlyAffectsSelectedScope(string action, int remaining)
        {
            var run = Guid.NewGuid();
            var members = Enumerable.Range(0, 25).Select(_ => new RunParticipant(Guid.NewGuid(), "Анна", "ИС")).ToList();
            var details = new RunDetails(new RunOptions("Сети", "ИС", 15), 1, members);
            _runs.Save(run, _version, DateTime.Now, details);
            var other = Guid.NewGuid();
            _runs.Save(other, _version, DateTime.Now, details);
            var ids = members.Select(_ => Guid.NewGuid()).ToList();
            for (int i = 0; i < members.Count; i++)
                _works.Save(ids[i], _version, Work(run, members[i].Id));
            _works.Save(Guid.NewGuid(), _version, Work(other, members[0].Id));
            _works.Save(Guid.NewGuid(), _version, Work());

            if (action == "test") _library.Remove("Сети");
            if (action == "work") _works.Delete(ids[0]);
            if (action == "run") _works.DeleteRun(run);

            Assert.Equal(remaining, _works.List().Count(w => w.RunId == run));
            Assert.Equal(remaining + 2, _works.List().Count);
            Assert.Equal(action == "run" ? 1 : 2, _runs.All().Count);
            Assert.Equal(action != "test", _library.Exists("Сети"));
            using var db = new StorageContext(_path);
            Assert.Equal(remaining + 2, db.SelectedOptions.Count());
            if (action == "test")
                Assert.Equal("Вопрос", Assert.Single(_works.Find(ids[0])!.Answers).QuestionText);
            else
                Assert.Throws<InvalidOperationException>(() => _works.Save(ids[0], _version, Work()));
        }

        [Fact]
        public void ErrorDeletingAnswersRollsBackWorkAndReceipt()
        {
            var id = Guid.NewGuid();
            _works.Save(id, _version, Work());
            using var db = new StorageContext(_path);
            db.Database.ExecuteSqlRaw("CREATE TRIGGER fail BEFORE DELETE ON StudentAnswers BEGIN SELECT RAISE(ABORT, 'fail'); END");
            Assert.Throws<SqliteException>(() => _works.Delete(id));
            Assert.False(_works.IsRemoved(id));
            Assert.NotNull(_works.Find(id));
        }

        public void Dispose()
        {
            using var db = new StorageContext(_path);
            SqliteConnection.ClearPool((SqliteConnection)db.Database.GetDbConnection());
            File.Delete(_path);
        }
    }
}
