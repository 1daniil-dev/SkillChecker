using System.Text.Json;
using Microsoft.Data.Sqlite;
using SkillChecker.Common.Models;
using SkillChecker.Data;

namespace SkillChecker.Tests
{
    public class ResultImporterTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("SkillCheckerTests-").FullName;
        private readonly string _dbPath;

        public ResultImporterTests()
        {
            _dbPath = Path.Combine(_folder, "test.db");
            DatabaseInitializer.EnsureCreated(_dbPath);
        }

        [Fact]
        public void UpgradeAddsSessionIdWithoutLosingExistingResults()
        {
            using (var db = new AppDbContext(_dbPath))
            {
                db.Results.Add(new ResultEntity { StudentName = "Анна", SourceFile = "legacy.json", Score = 80 });
                db.SaveChanges();
            }
            using (var connection = new SqliteConnection("Data Source=" + _dbPath))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "DROP TABLE Runs; ALTER TABLE Results DROP COLUMN ParticipantId; ALTER TABLE Results DROP COLUMN RunId";
                command.ExecuteNonQuery();
            }
            DatabaseInitializer.EnsureCreated(_dbPath);
            DatabaseInitializer.EnsureCreated(_dbPath);
            var id = Guid.NewGuid();
            File.WriteAllText(Path.Combine(_folder, "new.json"),
                JsonSerializer.Serialize(new TestResult { TestName = "Сети", RunId = id }));
            ResultImporter.ImportMissing(_dbPath, _folder);
            using var upgraded = new AppDbContext(_dbPath);
            var legacy = upgraded.Results.Single(r => r.SourceFile == "legacy.json");
            Assert.Null(legacy.RunId);
            Assert.Equal(80, legacy.Score);
            Assert.Equal(id, upgraded.Results.Single(r => r.SourceFile == "new.json").RunId);
        }

        [Fact]
        public void TwoRunsKeepSeparateRostersWithoutAnySubmittedWork()
        {
            var options = new Common.Protocol.RunOptions("Тест", "ИС", 15);
            var first = Guid.NewGuid();
            var second = Guid.NewGuid();
            var now = DateTime.Today.AddMinutes(-1);
            var details = new RunDetails(options, 2, new List<RunParticipant>());
            RunEntity.Save(_dbPath, first, now, details);
            RunEntity.Save(_dbPath, second, now.AddMinutes(2), details);
            details.Participants.Add(new RunParticipant(Guid.NewGuid(), "Анна", "ИС"));
            details.Participants.Add(new RunParticipant(Guid.NewGuid(), "Анна", "ИС"));
            RunEntity.Save(_dbPath, first, now.AddDays(1), details);
            using var db = new AppDbContext(_dbPath);
            Assert.Equal(2, db.Runs.Count());
            var row = db.Runs.Find(first)!;
            Assert.Equal(now, row.StartedAt);
            Assert.Equal(details.Participants, row.ReadDetails().Participants);
            Assert.Empty(db.Runs.Find(second)!.ReadDetails().Participants);
        }

        [Fact]
        public void ImportMissing_RestoresAnswersOnlyOnce()
        {
            File.WriteAllText(Path.Combine(_folder, "old.json"),
                "{\"studentName\":\"Иван\",\"testName\":\"Сети\",\"score\":100,\"answers\":[{\"isCorrect\":true}]}");

            ResultImporter.ImportMissing(_dbPath, _folder);
            ResultImporter.ImportMissing(_dbPath, _folder);

            using AppDbContext db = new AppDbContext(_dbPath);
            ResultEntity row = Assert.Single(db.Results);
            Assert.Equal("old.json", row.SourceFile);
            Assert.Equal("Иван", row.StudentName);
            Assert.Equal(100, row.Score);
            List<StudentAnswer>? answers = JsonSerializer.Deserialize<List<StudentAnswer>>(row.AnswersJson);
            Assert.True(Assert.Single(answers!).IsCorrect);
        }

        [Fact]
        public void ImportMissing_SkipsInvalidFilesAndKeepsExistingRows()
        {
            using AppDbContext db = new AppDbContext(_dbPath);
            db.Results.Add(new ResultEntity { SourceFile = "saved.json", Score = 75 });
            db.SaveChanges();
            File.WriteAllText(Path.Combine(_folder, "saved.json"), "{\"TestName\":\"Сети\"}");
            File.WriteAllText(Path.Combine(_folder, "broken.json"), "{");
            File.WriteAllText(Path.Combine(_folder, "empty.json"), "{}");
            File.WriteAllText(Path.Combine(_folder, "new.json"), "{\"TestName\":\"Базы данных\"}");

            ResultImporter.ImportMissing(_dbPath, _folder);

            Assert.Equal(2, db.Results.Count());
            Assert.Contains(db.Results, row => row.SourceFile == "saved.json" && row.Score == 75);
            Assert.Contains(db.Results, row => row.TestName == "Базы данных");
        }

        public void Dispose()
        {
            using SqliteConnection connection = new SqliteConnection("Data Source=" + _dbPath);
            SqliteConnection.ClearPool(connection);
            Directory.Delete(_folder, true);
        }
    }
}