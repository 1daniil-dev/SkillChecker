using System.Text;
using System.Text.Json;
using SkillChecker.Common.Models;
using SkillChecker.Data;

namespace SkillCheckerServer
{
    public partial class Server
    {
        private TestResult CalculateResult(string studentName, string group, string testName, List<Question> questions, List<List<int>> selectedAnswers, List<string> textAnswers)
        {
            TestResult result = new TestResult();
            result.StudentName = studentName;
            result.Group = group;
            result.TestName = testName;
            result.Date = DateTime.Now;
            result.TotalQuestions = questions.Count;

            int correctCount = 0;
            for (int i = 0; i < questions.Count; i++)
            {
                StudentAnswer answer = new StudentAnswer();
                answer.QuestionText = questions[i].Text;
                answer.CorrectIndex = questions[i].CorrectAnswerIndex;
                answer.QuestionType = questions[i].Type;
                answer.Options = questions[i].Options;
                answer.CorrectIndices = questions[i].CorrectAnswerIndices;

                if (questions[i].Type == QuestionTypes.Text)
                {
                    string typed = i < textAnswers.Count ? textAnswers[i] : "";
                    answer.TextAnswer = typed;
                    answer.AcceptableAnswers = questions[i].AcceptableAnswers;
                    answer.SelectedIndex = -1;
                    answer.IsCorrect = AnswerChecker.CheckTextAnswer(typed, questions[i].AcceptableAnswers);
                    if (answer.IsCorrect) correctCount++;
                }
                else if (i < selectedAnswers.Count && selectedAnswers[i].Count > 0)
                {
                    if (questions[i].Type == QuestionTypes.Multiple)
                    {
                        answer.SelectedIndices = selectedAnswers[i];
                        answer.SelectedIndex = selectedAnswers[i][0];

                        answer.IsCorrect = AnswerChecker.CheckAnswer(selectedAnswers[i], questions[i].CorrectAnswerIndices, QuestionTypes.Multiple);
                        if (answer.IsCorrect) correctCount++;
                    }
                    else
                    {
                        answer.SelectedIndex = selectedAnswers[i][0];
                        answer.IsCorrect = AnswerChecker.CheckAnswer(selectedAnswers[i], new List<int> { questions[i].CorrectAnswerIndex }, QuestionTypes.Single);
                        if (answer.IsCorrect) correctCount++;
                    }
                }
                else
                {
                    answer.SelectedIndex = -1;
                    answer.IsCorrect = false;
                }

                result.Answers.Add(answer);
            }

            result.CorrectAnswers = correctCount;
            if (questions.Count > 0)
            {
                result.Score = Math.Round((double)correctCount / questions.Count * 100, 1);
            }

            return result;
        }

        private string SanitizeFileName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                bool isInvalid = false;
                for (int j = 0; j < invalid.Length; j++)
                {
                    if (name[i] == invalid[j])
                    {
                        isInvalid = true;
                        break;
                    }
                }
                sb.Append(isInvalid ? '_' : name[i]);
            }
            return sb.ToString();
        }

        private string SaveResultToFile(TestResult result, string? receipt)
        {
            string resultsFolder = Path.Combine(Path.GetDirectoryName(_testsFolder) ?? "", "Results");
            Directory.CreateDirectory(resultsFolder);

            string safeName = SanitizeFileName(result.StudentName.Replace(" ", "_"));
            string safeTest = SanitizeFileName(result.TestName);
            if (safeName.Length > 40) safeName = safeName.Substring(0, 40);
            if (safeTest.Length > 40) safeTest = safeTest.Substring(0, 40);
            string fileName = receipt ?? $"result_{safeName}_{safeTest}_{result.Date:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.json";

            JsonSerializerOptions options = new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };

            string json = JsonSerializer.Serialize(result, options);
            var temp = Path.Combine(resultsFolder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(temp, json, Encoding.UTF8);
                File.Move(temp, Path.Combine(resultsFolder, fileName));
            }
            finally
            {
                File.Delete(temp);
            }
            return fileName;
        }

        private (bool Recorded, TestResult? Result) FindSubmission(string receipt)
        {
            using var db = new AppDbContext(DbPath);
            bool recorded = db.Results.Any(row => row.SourceFile == receipt);
            string path = Path.Combine(ResultsFolderPath, receipt);
            if (!File.Exists(path)) return (recorded, null);
            var result = JsonSerializer.Deserialize<TestResult>(File.ReadAllText(path))
                ?? throw new JsonException("Не удалось прочитать сохранённую работу.");
            return (recorded, result);
        }

        private void InitializeDatabase()
        {
            string? dbDir = Path.GetDirectoryName(_dbPath);
            if (dbDir != null) Directory.CreateDirectory(dbDir);
            DatabaseInitializer.EnsureCreated(_dbPath);
            ResultImporter.ImportMissing(_dbPath, ResultsFolderPath);
            Log("База данных: " + _dbPath);
        }

        private void SaveResultToDb(TestResult result, string sourceFile)
        {
            using (AppDbContext db = new AppDbContext(_dbPath))
            {
                db.Results.Add(ResultEntity.FromResult(result, sourceFile));
                db.SaveChanges();
            }
        }
    }
}
