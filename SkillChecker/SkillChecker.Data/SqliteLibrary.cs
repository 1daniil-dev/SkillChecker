using Microsoft.EntityFrameworkCore;
using SkillChecker.Common.Models;

namespace SkillChecker.Data
{
    public sealed class VersionQuestions(int versionId) : List<Question>
    {
        public int VersionId { get; } = versionId;
    }

    public sealed class SqliteLibrary(string path)
    {
        private static string Key(string name) => name.Trim().ToUpperInvariant();

        private static IQueryable<TestRow> Active(StorageContext db) =>
            db.Tests.Where(t => t.ArchivedAt == null);

        public List<string> Names()
        {
            using var db = new StorageContext(path);
            return Active(db).OrderBy(t => t.NameKey).Select(t => t.Name).ToList();
        }

        public bool Exists(string name)
        {
            using var db = new StorageContext(path);
            return Active(db).Any(t => t.NameKey == Key(name));
        }

        public Dictionary<string, TestSettings> Settings()
        {
            using var db = new StorageContext(path);
            return Active(db).AsNoTracking().AsEnumerable().ToDictionary(t => t.Name, t => new TestSettings
            {
                StartTime = t.StartTime is DateTime start ? DateTime.SpecifyKind(start, DateTimeKind.Utc).ToLocalTime() : null,
                TimeMinutes = t.TimeMinutes,
                Visible = t.Visible
            }, StringComparer.OrdinalIgnoreCase);
        }

        public VersionQuestions Read(string name)
        {
            using var db = new StorageContext(path);
            var id = Active(db).Where(t => t.NameKey == Key(name)).SelectMany(t => t.Versions)
                .OrderByDescending(v => v.Number).Select(v => v.Id).FirstOrDefault();
            if (id == 0) throw new InvalidOperationException("Тест не найден.");
            return ReadVersion(db, id);
        }

        internal static VersionQuestions ReadVersion(StorageContext db, int id)
        {
            var list = new VersionQuestions(id);
            var rows = db.Questions.AsNoTracking().Where(q => q.TestVersionId == id)
                .Include(q => q.Options).Include(q => q.Accepted).AsSplitQuery().OrderBy(q => q.Position);
            foreach (var row in rows)
            {
                var question = new Question { Text = row.Text, Type = row.Type };
                foreach (var option in row.Options.OrderBy(o => o.Position))
                {
                    question.Options.Add(option.Text);
                    if (!option.IsCorrect) continue;
                    if (row.Type == QuestionTypes.Single) question.CorrectAnswerIndex = option.Position;
                    else question.CorrectAnswerIndices.Add(option.Position);
                }
                question.AcceptableAnswers = row.Accepted.OrderBy(a => a.Position).Select(a => a.Text).ToList();
                list.Add(question);
            }
            return list;
        }

        private static QuestionRow ConvertQuestion(Question question, int position)
        {
            var row = new QuestionRow { Position = position, Text = question.Text, Type = question.Type };
            if (question.Type == QuestionTypes.Text)
            {
                row.Accepted = question.AcceptableAnswers.Select((text, i) =>
                    new AcceptedRow { Position = i, Text = text }).ToList();
            }
            else
            {
                row.Options = question.Options.Select((text, i) => new OptionRow
                {
                    Position = i,
                    Text = text,
                    IsCorrect = question.Type == QuestionTypes.Single
                        ? question.CorrectAnswerIndex == i : question.CorrectAnswerIndices.Contains(i)
                }).ToList();
            }
            return row;
        }

        private static void ApplySettings(TestRow row, TestSettings settings)
        {
            if (!TestSettings.IsValidDuration(settings.TimeMinutes))
                throw new ArgumentOutOfRangeException(nameof(settings), "Недопустимая длительность.");
            row.TimeMinutes = settings.TimeMinutes;
            row.StartTime = settings.StartTime?.ToUniversalTime();
            row.Visible = settings.Visible;
        }

        public void UpdateSettings(string name, TestSettings settings)
        {
            using var db = new StorageContext(path);
            var row = Active(db).Single(t => t.NameKey == Key(name));
            ApplySettings(row, settings);
            db.SaveChanges();
        }

        public void Save(string name, List<Question> questions, TestSettings? settings = null, int? expectedVersion = null)
        {
            if (!TestNameRules.IsValid(name)) throw new ArgumentException("Недопустимое название теста.");
            TestDocument.ValidateQuestions(questions);
            using var db = new StorageContext(path);
            using var transaction = db.Database.BeginTransaction();
            var row = Active(db).SingleOrDefault(t => t.NameKey == Key(name));
            var current = row == null ? null : db.TestVersions.Where(v => v.TestId == row.Id)
                .OrderByDescending(v => v.Number).FirstOrDefault();
            if (expectedVersion.HasValue && expectedVersion.Value != (current?.Id ?? 0))
                throw new InvalidOperationException("Тест изменён. Откройте его заново.");
            if (row == null)
            {
                row = new TestRow { Name = name, NameKey = Key(name), Visible = true };
                db.Tests.Add(row);
            }
            if (settings != null) ApplySettings(row, settings);

            if (current == null || !SameQuestions(ReadVersion(db, current.Id), questions))
            {
                row.Versions.Add(new VersionRow
                {
                    Number = (current?.Number ?? 0) + 1,
                    CreatedAt = DateTime.UtcNow,
                    Questions = questions.Select(ConvertQuestion).ToList()
                });
            }
            db.SaveChanges();
            transaction.Commit();
        }

        private static bool SameQuestions(List<Question> left, List<Question> right) =>
            left.Count == right.Count && left.Zip(right).All(pair =>
            {
                var (a, b) = pair;
                if (a.Text != b.Text || a.Type != b.Type) return false;
                if (a.Type == QuestionTypes.Text) return a.AcceptableAnswers.SequenceEqual(b.AcceptableAnswers);
                if (!a.Options.SequenceEqual(b.Options)) return false;
                return a.Type == QuestionTypes.Single ? a.CorrectAnswerIndex == b.CorrectAnswerIndex :
                    a.CorrectAnswerIndices.SequenceEqual(b.CorrectAnswerIndices.Order());
            });

        public void Remove(string name)
        {
            using var db = new StorageContext(path);
            var row = Active(db).Single(t => t.NameKey == Key(name));
            row.ArchivedAt = DateTime.UtcNow;
            db.SaveChanges();
        }

        public void Copy(string name, string target) =>
            Save(target, Read(name), Settings()[name], expectedVersion: 0);
    }
}
