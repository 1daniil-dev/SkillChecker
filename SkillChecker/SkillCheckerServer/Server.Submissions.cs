using System.Security.Cryptography;
using System.Text.Json;
using SkillChecker.Common.Models;
using SkillChecker.Common.Protocol;

namespace SkillCheckerServer
{
    public partial class Server
    {
        private ProtocolMessage Submit(ProtocolMessage request, Submission data, long connection, Guid session,
            DateTimeOffset receivedAt, Guid? submissionId = null)
        {
            if (string.IsNullOrWhiteSpace(data.StudentName) || string.IsNullOrWhiteSpace(data.Group) ||
                string.IsNullOrWhiteSpace(data.TestName) || data.Answers == null || data.TextAnswers == null)
                return request.Error("Не заполнены данные работы.");

            TestResult result;
            Guid key = submissionId ?? Guid.NewGuid();
            Grade grade;
            SubmissionReceipt? receipt = null;
            bool notify;
            lock (_stateLock)
            {
                var owner = Monitor.Find(connection, session);
                if (submissionId.HasValue || data.RunId != null || _access != null)
                {
                    if (owner == null || owner.StudentName != data.StudentName || owner.Group != data.Group)
                        return request.Error("Данные участника изменились.");
                }

                string? fingerprint = null;
                TestResult? previous = null;
                if (submissionId.HasValue)
                {
                    if (Works.IsRemoved(key)) return request.Error("Работа удалена преподавателем.");
                    var bytes = JsonSerializer.SerializeToUtf8Bytes(new { session, data });
                    fingerprint = Convert.ToHexString(SHA256.HashData(bytes));
                    previous = Works.Find(key);
                }

                notify = previous == null;
                if (previous != null)
                {
                    if (previous.SubmissionFingerprint != fingerprint)
                        return request.Error("Идентификатор сдачи принадлежит другой работе.");
                    result = previous;
                    grade = GradeFor(result);
                }
                else
                {
                    var error = ValidateSubmission(data, session, receivedAt, out var questions, out var versionId);
                    if (error != null) return request.Error(error);

                    if (versionId is null or <= 0) return request.Error("Версия теста недоступна.");
                    result = CalculateResult(data.StudentName, data.Group, data.TestName, questions, data.Answers, data.TextAnswers);
                    result.RunId = data.RunId;
                    result.SubmissionFingerprint = fingerprint;
                    if (data.RunId.HasValue)
                    {
                        SaveRoster();
                        result.ParticipantId = session;
                    }
                    Works.Save(key, versionId.Value, result);
                    grade = GradeFor(result);
                    if (data.RunId.HasValue && _run != null)
                    {
                        _run.MarkSubmitted(session);
                        _members[session] = _members[session] with { Score = result.Score, SubmissionId = key };
                        _grades[session] = grade;
                    }
                    if (!data.RunId.HasValue) _independent.Remove(session);
                }

                bool deferred = result.RunId.HasValue && _run?.Id == result.RunId && !_run.CanReview;
                if (SeparateReview)
                {
                    _grants[key] = new ReviewGrant(session, result.RunId, DateTimeOffset.UtcNow.AddMinutes(10));
                    receipt = new SubmissionReceipt(key, result.Score, result.CorrectAnswers, result.TotalQuestions,
                        deferred ? ReviewStatus.Pending : ReviewStatus.Available);
                }
                else if (deferred)
                    grade = grade with { Answers = new List<GradedAnswer>() };
            }

            if (session != Guid.Empty && notify)
            {
                int answered = result.Answers.Count(answer => answer.SelectedIndex >= 0 ||
                    !string.IsNullOrWhiteSpace(answer.TextAnswer));
                Monitor.Complete(connection, session, data.TestName, answered, result.TotalQuestions);
            }
            if (notify) ResultSubmitted?.Invoke(result, key);
            return request.Reply(Commands.Result, (object?)receipt ?? grade);
        }

        private static Grade GradeFor(TestResult result)
        {
            var graded = new List<GradedAnswer>();
            foreach (var answer in result.Answers)
            {
                var indices = answer.QuestionType == QuestionTypes.Multiple
                    ? answer.CorrectIndices : new List<int> { answer.CorrectIndex };
                graded.Add(new GradedAnswer(answer.IsCorrect, indices, answer.AcceptableAnswers));
            }
            return new Grade(result.Score, result.CorrectAnswers, graded);
        }

        private string? ValidateSubmission(Submission data, Guid session, DateTimeOffset receivedAt, out List<Question> questions, out int? versionId)
        {
            versionId = null;
            questions = new List<Question>();
            if (data.AttemptId.HasValue && data.RunId.HasValue) return "Некорректная попытка.";
            if (data.RunId.HasValue)
            {
                if (_run == null || _run.Id != data.RunId || _run.Options.Test != data.TestName ||
                    !_run.CanSubmit(session, receivedAt))
                    return "Приём работы закрыт.";
                questions = _runQuestions;
                versionId = RunVersionId;
            }
            else if (_independent.TryGetValue(session, out var attempt) && attempt.Test == data.TestName)
            {
                if (attempt.RequiresId ? data.AttemptId != attempt.Id : data.AttemptId.HasValue)
                    return "Работа относится к другой попытке.";
                if (attempt.IsExpired(receivedAt))
                {
                    _independent.Remove(session);
                    return "Время приёма работы истекло.";
                }
                questions = attempt.Questions;
                versionId = attempt.VersionId;
            }
            else
            {
                if (data.AttemptId.HasValue || _run != null || _access != null ||
                    !Library.Settings().TryGetValue(data.TestName, out var settings) || !settings.Visible || settings.StartTime > DateTime.Now)
                    return "Тест недоступен.";
                var legacy = Library.Read(data.TestName);
                questions = legacy;
                versionId = legacy.VersionId;
            }
            if (data.Answers.Count != questions.Count || data.TextAnswers.Count != questions.Count)
                return "Число ответов не совпадает с числом вопросов.";

            for (int i = 0; i < questions.Count; i++)
            {
                var values = data.Answers[i];
                var question = questions[i];
                if (values == null || data.TextAnswers[i] == null ||
                    (question.Type == QuestionTypes.Single && values.Count > 1) ||
                    values.Exists(index => index < 0 || index >= question.Options.Count) ||
                    new HashSet<int>(values).Count != values.Count)
                    return "Некорректный ответ на вопрос " + (i + 1);
            }
            return null;
        }
    }
}
