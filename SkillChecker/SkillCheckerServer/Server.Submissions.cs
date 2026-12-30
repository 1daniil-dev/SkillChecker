using System.Security.Cryptography;
using System.Text.Json;
using SkillChecker.Common.Models;
using SkillChecker.Common.Protocol;

namespace SkillCheckerServer
{
    public partial class Server
    {
        private ProtocolMessage Submit(ProtocolMessage request, Submission data, long connection, Guid session,
            Guid? submissionId = null)
        {
            if (string.IsNullOrWhiteSpace(data.StudentName) || string.IsNullOrWhiteSpace(data.Group) ||
                string.IsNullOrWhiteSpace(data.TestName) || data.Answers == null || data.TextAnswers == null)
                return request.Error("Не заполнены данные работы.");

            TestResult result;
            string file;
            Grade grade;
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
                string? receipt = null;
                bool recorded = false;
                TestResult? previous = null;
                if (submissionId is Guid id)
                {
                    receipt = $"result_{id:N}.json";
                    var bytes = JsonSerializer.SerializeToUtf8Bytes(new { session, data });
                    fingerprint = Convert.ToHexString(SHA256.HashData(bytes));
                    (recorded, previous) = FindSubmission(receipt);
                }

                // Подтверждение уже принятой работы доступно и после закрытия приёма.
                if (previous != null && receipt != null)
                {
                    file = receipt;
                    if (previous.SubmissionFingerprint != fingerprint)
                        return request.Error("Идентификатор сдачи принадлежит другой работе.");
                    result = previous;
                    grade = GradeFor(result);
                }
                else
                {
                    if (recorded)
                        return request.Error("Работа уже записана, но её файл недоступен. Обратитесь к преподавателю.");
                    var error = ValidateSubmission(data, session, out var questions, out var versionId);
                    if (error != null) return request.Error(error);

                    if (versionId is <= 0) return request.Error("Версия теста недоступна.");
                    result = CalculateResult(data.StudentName, data.Group, data.TestName, questions, data.Answers, data.TextAnswers);
                    result.RunId = data.RunId;
                    result.SubmissionFingerprint = fingerprint;
                    if (data.RunId.HasValue)
                    {
                        SaveRoster();
                        result.ParticipantId = session;
                    }
                    file = SaveResultToFile(result, receipt);
                    grade = GradeFor(result);
                    if (data.RunId.HasValue && _run != null)
                    {
                        _run.MarkSubmitted(session);
                        _members[session] = _members[session] with { Score = result.Score, File = file };
                        _grades[session] = grade;
                    }
                    if (!data.RunId.HasValue) _independent.Remove(session);
                }

                // Если запись SQLite прервалась после сохранения JSON, завершаем её при повторе.
                notify = !recorded;
                if (notify) SaveResultToDb(result, file);
                if (result.RunId.HasValue && _run?.Id == result.RunId && !_run.CanReview)
                    grade = grade with { Answers = new List<GradedAnswer>() };
            }

            if (session != Guid.Empty && notify)
            {
                int answered = result.Answers.Count(answer => answer.SelectedIndex >= 0 ||
                    !string.IsNullOrWhiteSpace(answer.TextAnswer));
                Monitor.Complete(connection, session, data.TestName, answered, result.TotalQuestions);
            }
            if (notify) ResultSubmitted?.Invoke(result, file);
            return request.Reply(Commands.Result, grade);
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

        private string? ValidateSubmission(Submission data, Guid session, out List<Question> questions, out int? versionId)
        {
            versionId = null;
            questions = new List<Question>();
            if (data.AttemptId.HasValue && data.RunId.HasValue) return "Некорректная попытка.";
            if (data.RunId.HasValue)
            {
                if (_run == null || _run.Id != data.RunId || _run.Options.Test != data.TestName ||
                    !_run.CanSubmit(session, DateTimeOffset.UtcNow))
                    return "Приём работы закрыт.";
                questions = _runQuestions;
                versionId = RunVersionId;
            }
            else if (_independent.TryGetValue(session, out var attempt) && attempt.Test == data.TestName)
            {
                if (attempt.RequiresId ? data.AttemptId != attempt.Id : data.AttemptId.HasValue)
                    return "Работа относится к другой попытке.";
                if (attempt.IsExpired(DateTimeOffset.UtcNow))
                {
                    _independent.Remove(session);
                    return "Время приёма работы истекло.";
                }
                questions = attempt.Questions;
                versionId = attempt.VersionId;
            }
            else
            {
                LoadSettings();
                _testSettings.TryGetValue(data.TestName, out var settings);
                if (data.AttemptId.HasValue || _run != null || _access != null || !_tests.TryGetValue(data.TestName, out var legacy) ||
                    settings?.Visible == false || settings?.StartTime > DateTime.Now)
                    return "Тест недоступен.";
                questions = legacy;
                versionId = (legacy as SkillChecker.Data.VersionQuestions)?.VersionId;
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
