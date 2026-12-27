using System.Text.Json;

namespace SkillChecker.Common.Models
{
    public sealed class TestDocument
    {
        public string? Name { get; set; }
        public List<Question> Questions { get; set; } = new();
        public TestSettings? Settings { get; set; }

        public static TestDocument Parse(string json)
        {
            using var document = JsonDocument.Parse(json);
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var test = document.RootElement.ValueKind == JsonValueKind.Array
                ? new TestDocument { Questions = document.RootElement.Deserialize<List<Question>>(options)! }
                : document.RootElement.Deserialize<TestDocument>(options);
            if (test?.Questions == null || test.Questions.Count == 0)
                throw new JsonException("В файле нет вопросов.");
            if (test.Settings?.TimeMinutes is < 0 or > 1440)
                throw new JsonException("Укажите длительность от 0 до 1440 минут.");
            if (test.Settings?.StartTime is DateTime start)
                test.Settings.StartTime = start.Kind == DateTimeKind.Unspecified
                    ? DateTime.SpecifyKind(start, DateTimeKind.Local)
                    : start.ToLocalTime();
            foreach (var q in test.Questions)
            {
                if (q == null || string.IsNullOrWhiteSpace(q.Text) || q.Options == null ||
                    q.CorrectAnswerIndices == null || q.AcceptableAnswers == null ||
                    q.Type is not (QuestionTypes.Single or QuestionTypes.Multiple or QuestionTypes.Text) ||
                    (q.Type != QuestionTypes.Text && q.Options.Count < 2) || q.Options.Any(string.IsNullOrWhiteSpace) ||
                    q.Type == QuestionTypes.Single && (q.CorrectAnswerIndex < 0 || q.CorrectAnswerIndex >= q.Options.Count) ||
                    q.Type == QuestionTypes.Multiple && (q.CorrectAnswerIndices.Count == 0 ||
                        new HashSet<int>(q.CorrectAnswerIndices).Count != q.CorrectAnswerIndices.Count ||
                        q.CorrectAnswerIndices.Any(i => i < 0 || i >= q.Options.Count)) ||
                    q.Type == QuestionTypes.Text && (q.AcceptableAnswers.Count == 0 || q.AcceptableAnswers.Any(string.IsNullOrWhiteSpace)))
                    throw new JsonException("Проверьте формулировку вопроса и правильные ответы.");
            }
            return test;
        }
    }
}
