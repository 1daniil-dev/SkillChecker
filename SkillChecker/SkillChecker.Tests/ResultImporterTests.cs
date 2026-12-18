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