using System.Text.Json;
using SkillChecker.Common.Models;

namespace SkillChecker.Data
{
    public static class ResultImporter
    {
        public static void ImportMissing(string dbPath, string resultsFolder)
        {
            if (!Directory.Exists(resultsFolder)) return;

            using AppDbContext db = new AppDbContext(dbPath);
            JsonSerializerOptions options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            foreach (string path in Directory.GetFiles(resultsFolder, "*.json"))
            {
                string fileName = Path.GetFileName(path);
                if (db.Results.Any(row => row.SourceFile == fileName)) continue;

                try
                {
                    TestResult? result = JsonSerializer.Deserialize<TestResult>(File.ReadAllText(path), options);
                    if (result == null || string.IsNullOrWhiteSpace(result.TestName) ||
                        result.StudentName == null || result.Group == null || result.Answers == null)
                    {
                        continue;
                    }
                    db.Results.Add(ResultEntity.FromResult(result, fileName));
                }
                catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException)
                {
                    Console.WriteLine($"Ошибка чтения результата {fileName}: {ex.Message}");
                }
            }
            db.SaveChanges();
        }
    }
}