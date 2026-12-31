using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SkillChecker.Common.Models;

namespace SkillChecker.Data
{
    public sealed record WorkSummary(Guid SubmissionId, Guid? RunId, Guid? ParticipantId,
        string StudentName, string Group, string TestName, DateTime Date,
        int TotalQuestions, int CorrectAnswers, double Score, int Answered);

    public sealed class WorkStore(string path)
    {
        public void Save(Guid submissionId, int versionId, TestResult work)
        {
            using var db = new StorageContext(path);
            using var transaction = db.Database.BeginTransaction();
            if (db.RemovedSubmissions.Any(s => s.Id == submissionId))
                throw new InvalidOperationException("Работа удалена преподавателем.");
            if (work.RunId.HasValue && !db.Runs.Any(r => r.Id == work.RunId && r.TestVersionId == versionId))
                throw new InvalidOperationException("Версия теста не соответствует запуску.");

            var questions = db.Questions.AsNoTracking().Where(q => q.TestVersionId == versionId)
                .Include(q => q.Options).OrderBy(q => q.Position).ToList();
            if (questions.Count == 0 || questions.Count != work.Answers.Count || questions.Count != work.TotalQuestions)
                throw new InvalidOperationException("Состав работы не соответствует версии теста.");

            var row = new WorkRow
            {
                TestVersionId = versionId, SubmissionId = submissionId, SubmissionFingerprint = work.SubmissionFingerprint,
                RunId = work.RunId, ParticipantId = work.ParticipantId, StudentName = work.StudentName,
                Group = work.Group, TestName = work.TestName, Date = work.Date.ToUniversalTime(),
                TotalQuestions = work.TotalQuestions, CorrectAnswers = work.CorrectAnswers, Score = work.Score
            };
            for (int i = 0; i < questions.Count; i++)
            {
                var question = questions[i];
                var answer = work.Answers[i];
                var saved = new WorkAnswerRow
                {
                    QuestionId = question.Id, Position = i, TextAnswer = answer.TextAnswer, IsCorrect = answer.IsCorrect
                };
                var selected = answer.SelectedIndices;
                if (question.Type == QuestionTypes.Single && answer.SelectedIndex >= 0)
                    selected = [answer.SelectedIndex];
                foreach (int index in selected)
                {
                    var option = question.Options.Single(o => o.Position == index);
                    saved.Selections.Add(new SelectionRow { QuestionOptionId = option.Id, Position = saved.Selections.Count });
                }
                row.Answers.Add(saved);
            }
            db.Results.Add(row);
            db.SaveChanges();
            transaction.Commit();
        }

        public TestResult? Find(Guid submissionId)
        {
            using var db = new StorageContext(path);
            var row = db.Results.AsNoTrackingWithIdentityResolution().AsSplitQuery()
                .Include(w => w.Answers).ThenInclude(a => a.Question).ThenInclude(q => q.Options)
                .Include(w => w.Answers).ThenInclude(a => a.Question).ThenInclude(q => q.Accepted)
                .Include(w => w.Answers).ThenInclude(a => a.Selections)
                .SingleOrDefault(w => w.SubmissionId == submissionId);
            if (row == null) return null;
            return new TestResult
            {
                RunId = row.RunId, ParticipantId = row.ParticipantId, StudentName = row.StudentName,
                Group = row.Group, TestName = row.TestName, Date = DateTime.SpecifyKind(row.Date, DateTimeKind.Utc).ToLocalTime(),
                TotalQuestions = row.TotalQuestions, CorrectAnswers = row.CorrectAnswers, Score = row.Score,
                SubmissionFingerprint = row.SubmissionFingerprint,
                Answers = row.Answers.OrderBy(a => a.Position).Select(ReadAnswer).ToList()
            };
        }

        public List<WorkSummary> List()
        {
            using var db = new StorageContext(path);
            // Считаем вопросы, а не отдельные выбранные варианты. Подробности загружаются только в Find.
            return db.Results.OrderByDescending(w => w.Date)
                .Select(w => new WorkSummary(w.SubmissionId, w.RunId, w.ParticipantId,
                    w.StudentName, w.Group, w.TestName, w.Date, w.TotalQuestions, w.CorrectAnswers, w.Score,
                    w.Answers.Count(a => a.Selections.Any() || (a.TextAnswer != "" && Regex.IsMatch(a.TextAnswer, @"\S")))))
                .ToList();
        }

        public bool IsRemoved(Guid id)
        {
            using var db = new StorageContext(path);
            return db.RemovedSubmissions.Any(s => s.Id == id);
        }

        public void Delete(Guid id) => Remove(id, null);

        public void DeleteRun(Guid runId) => Remove(null, runId);

        public void Clear() => Remove(null, null);

        private void Remove(Guid? submissionId, Guid? runId)
        {
            using var db = new StorageContext(path);
            using var transaction = db.Database.BeginTransaction();
            IQueryable<WorkRow> works = db.Results;
            if (submissionId.HasValue) works = works.Where(w => w.SubmissionId == submissionId.Value);
            if (runId.HasValue) works = works.Where(w => w.RunId == runId.Value);

            // Оставляем только код принятой сдачи. Повторный пакет не должен восстановить удалённую работу.
            foreach (var id in works.Where(w => w.SubmissionFingerprint != null).Select(w => w.SubmissionId))
                db.RemovedSubmissions.Add(new RemovedSubmission { Id = id });
            db.SaveChanges();
            works.ExecuteDelete();
            if (!submissionId.HasValue)
            {
                if (runId.HasValue) db.Runs.Where(r => r.Id == runId.Value).ExecuteDelete();
                else db.Runs.ExecuteDelete();
            }
            transaction.Commit();
        }

        private static StudentAnswer ReadAnswer(WorkAnswerRow row)
        {
            var question = row.Question;
            var options = question.Options.OrderBy(o => o.Position).ToList();
            var correct = options.Where(o => o.IsCorrect).Select(o => o.Position).ToList();
            var selected = row.Selections.OrderBy(s => s.Position)
                .Select(s => options.Single(o => o.Id == s.QuestionOptionId).Position).ToList();
            return new StudentAnswer
            {
                QuestionText = question.Text, QuestionType = question.Type, IsCorrect = row.IsCorrect,
                Options = options.Select(o => o.Text).ToList(),
                CorrectIndex = question.Type == QuestionTypes.Single ? correct.Single() : -1,
                CorrectIndices = question.Type == QuestionTypes.Multiple ? correct : [],
                SelectedIndex = selected.FirstOrDefault(-1),
                SelectedIndices = question.Type == QuestionTypes.Multiple ? selected : [],
                TextAnswer = row.TextAnswer,
                AcceptableAnswers = question.Accepted.OrderBy(a => a.Position).Select(a => a.Text).ToList()
            };
        }
    }
}
