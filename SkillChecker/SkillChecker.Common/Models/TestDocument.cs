using System.Text.Json;

namespace SkillChecker.Common.Models
{
    public sealed class TestDocument
    {
        public string? Name { get; set; }
        public List<Question> Questions { get; set; } = new();
        public TestSettings? Settings { get; set; }

        private readonly HashSet<string> _provided = new(StringComparer.OrdinalIgnoreCase);

        public TestSettings ResolveSettings(TestSettings? previous) => new()
        {
            StartTime = _provided.Contains(nameof(TestSettings.StartTime)) ? Settings!.StartTime : previous?.StartTime,
            TimeMinutes = _provided.Contains(nameof(TestSettings.TimeMinutes)) ? Settings!.TimeMinutes : previous?.TimeMinutes ?? 0,
            Visible = _provided.Contains(nameof(TestSettings.Visible)) ? Settings!.Visible : previous?.Visible ?? false
        };

        public static string Export(string name, List<Question> questions, TestSettings settings,
            bool duration, bool start, bool access)
        {
            ValidateQuestions(questions);
            var fields = new Dictionary<string, object?>();
            if (duration) fields[nameof(TestSettings.TimeMinutes)] = settings.TimeMinutes;
            if (start) fields[nameof(TestSettings.StartTime)] = settings.StartTime;
            if (access) fields[nameof(TestSettings.Visible)] = settings.Visible;
            return JsonSerializer.Serialize(new { Name = name, Questions = questions, Settings = fields },
                new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        }

        public static TestDocument Parse(string json)
        {
            using var document = JsonDocument.Parse(json);
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var test = document.RootElement.ValueKind == JsonValueKind.Array
                ? new TestDocument { Questions = document.RootElement.Deserialize<List<Question>>(options)! }
                : document.RootElement.Deserialize<TestDocument>(options);
            if (test?.Questions == null || test.Questions.Count == 0)
                throw new JsonException("В файле нет вопросов.");
            if (test.Settings != null && !TestSettings.IsValidDuration(test.Settings.TimeMinutes))
                throw new JsonException($"Укажите длительность от 0 до {TestSettings.MaxMinutes} минут.");
            if (test.Settings?.StartTime is DateTime start)
                test.Settings.StartTime = start.Kind == DateTimeKind.Unspecified
                    ? DateTime.SpecifyKind(start, DateTimeKind.Local)
                    : start.ToLocalTime();
            if (test.Settings != null)
            {
                foreach (var member in document.RootElement.EnumerateObject())
                    if (member.Name.Equals(nameof(Settings), StringComparison.OrdinalIgnoreCase) && member.Value.ValueKind == JsonValueKind.Object)
                        foreach (var property in member.Value.EnumerateObject()) test._provided.Add(property.Name);
            }
            ValidateQuestions(test.Questions);
            return test;
        }

        public static List<Question> ReadQuestions(string json)
        {
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var questions = JsonSerializer.Deserialize<List<Question>>(json, options);
            if (questions == null || questions.Count == 0)
                throw new JsonException("В файле нет вопросов.");
            ValidateQuestions(questions);
            return questions;
        }

        public static bool HasDuplicateOptions(IEnumerable<string> options)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            return options.Any(option => !seen.Add(option.Trim()));
        }

        public static void ValidateQuestions(List<Question> questions)
        {
            if (questions.Count == 0) throw new JsonException("В тесте нет вопросов.");
            for (int i = 0; i < questions.Count; i++)
            {
                var q = questions[i];
                if (q?.Type == QuestionTypes.Single && q.CorrectAnswerIndex < 0)
                    throw new JsonException($"Вопрос {i + 1}: укажите правильный вариант ответа.");
                if (q == null || string.IsNullOrWhiteSpace(q.Text) || q.Options == null ||
                    q.CorrectAnswerIndices == null || q.AcceptableAnswers == null ||
                    q.Type is not (QuestionTypes.Single or QuestionTypes.Multiple or QuestionTypes.Text) ||
                    (q.Type != QuestionTypes.Text && q.Options.Count < 2) || q.Options.Any(string.IsNullOrWhiteSpace) ||
                    q.Type == QuestionTypes.Single && q.CorrectAnswerIndex >= q.Options.Count ||
                    q.Type == QuestionTypes.Multiple && (q.CorrectAnswerIndices.Count == 0 ||
                        new HashSet<int>(q.CorrectAnswerIndices).Count != q.CorrectAnswerIndices.Count ||
                        q.CorrectAnswerIndices.Any(i => i < 0 || i >= q.Options.Count)) ||
                    q.Type == QuestionTypes.Text && (q.AcceptableAnswers.Count == 0 || q.AcceptableAnswers.Any(string.IsNullOrWhiteSpace)))
                    throw new JsonException($"Вопрос {i + 1}: проверьте формулировку и правильные ответы.");
                if (q.Type != QuestionTypes.Text && HasDuplicateOptions(q.Options))
                    throw new JsonException($"Вопрос {i + 1}: варианты ответа должны различаться.");
            }
        }
    }
}
