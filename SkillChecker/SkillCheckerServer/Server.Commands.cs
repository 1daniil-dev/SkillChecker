using SkillChecker.Common.Models;
using SkillChecker.Common.Protocol;

namespace SkillCheckerServer
{
    public partial class Server
    {
        private readonly Dictionary<Guid, (string Test, List<Question> Questions, DateTimeOffset? Deadline)> _independent = new();

        private ProtocolMessage ProcessCommand(ProtocolMessage request, long connection, Guid session)
        {
            if (request.Type == ProtocolMessage.Hello || request.Type == ProtocolMessage.Ping)
                return request.Reply(request.Type, true);

            if (request.Type == Commands.SubmitAnswers)
                return Submit(request, request.Body<Submission>(), connection, session);

            lock (_stateLock)
            {
                if (_independent.Count > 0 && request.Type == Commands.GetTests)
                {
                    var now = DateTimeOffset.UtcNow;
                    foreach (var entry in _independent)
                        if (entry.Value.Deadline < now) _independent.Remove(entry.Key);
                }
                if (request.Type is RunState.Command or RunState.Leave) return SessionStatus(request, connection, session);
                if (request.Type == Commands.GetTest && request.Payload.ValueKind == System.Text.Json.JsonValueKind.Object)
                    return SessionQuestions(request, connection, session);
                LoadSettings();
                ReloadTestsIfNeeded();
                if (request.Type == Commands.GetTests)
                {
                    var tests = new List<TestListing>();
                    foreach (string name in _tests.Keys)
                    {
                        _testSettings.TryGetValue(name, out var settings);
                        if (_run == null && (_access?.Contains(name) ?? settings?.Visible != false))
                            tests.Add(new TestListing(name, _access == null ? settings?.StartTime : null, settings?.TimeMinutes ?? 0));
                    }
                    return request.Reply(Commands.TestsList, tests);
                }

                if (request.Type != Commands.GetTest)
                    return request.Error("Неизвестная команда.");

                string testName = request.Body<string>();
                _testSettings.TryGetValue(testName, out var config);
                if (_run != null || !_tests.TryGetValue(testName, out var questions) || !(_access?.Contains(testName) ?? config?.Visible != false))
                    return request.Error("Тест недоступен.");

                var views = new List<QuestionView>();
                DateTime? waitUntil = _access == null && config?.StartTime > DateTime.Now ? config.StartTime : null;
                if (waitUntil == null)
                {
                    if (_access != null)
                    {
                        if (Monitor.Find(connection, session) == null) return request.Error("Подключитесь к преподавателю.");
                        DateTimeOffset? deadline = config?.TimeMinutes > 0
                            ? DateTimeOffset.UtcNow.AddMinutes(config.TimeMinutes).AddSeconds(10) : null;
                        _independent[session] = (testName, questions, deadline);
                    }
                    foreach (Question question in questions)
                    {
                        views.Add(new QuestionView { Text = question.Text, Type = question.Type, Options = question.Options });
                    }
                }
                return request.Reply(Commands.TestData, new TestContent(views, waitUntil, config?.TimeMinutes ?? 0));
            }
        }

        private ProtocolMessage Submit(ProtocolMessage request, Submission data, long connection, Guid session)
        {
            if (string.IsNullOrWhiteSpace(data.StudentName) || string.IsNullOrWhiteSpace(data.Group) ||
                string.IsNullOrWhiteSpace(data.TestName) || data.Answers == null || data.TextAnswers == null)
                return request.Error("Не заполнены данные работы.");

            TestResult result;
            int answered = 0;
            string file;
            Grade grade;
            var graded = new List<GradedAnswer>();
            lock (_stateLock)
            {
                List<Question> questions;
                var owner = Monitor.Find(connection, session);
                if (data.RunId != null || _access != null)
                {
                    if (owner == null || owner.StudentName != data.StudentName || owner.Group != data.Group)
                        return request.Error("Данные участника изменились.");
                }
                if (data.RunId.HasValue)
                {
                    if (_run == null || _run.Id != data.RunId || _run.Options.Test != data.TestName ||
                        !_run.CanSubmit(session, DateTimeOffset.UtcNow))
                        return request.Error("Приём работы закрыт.");
                    questions = _runQuestions;
                }
                else if (_independent.TryGetValue(session, out var attempt) && attempt.Test == data.TestName)
                {
                    if (attempt.Deadline < DateTimeOffset.UtcNow)
                    {
                        _independent.Remove(session);
                        return request.Error("Время приёма работы истекло.");
                    }
                    questions = attempt.Questions;
                }
                else
                {
                    LoadSettings();
                    _testSettings.TryGetValue(data.TestName, out var settings);
                    if (_run != null || _access != null || !_tests.TryGetValue(data.TestName, out var legacy) ||
                        settings?.Visible == false || settings?.StartTime > DateTime.Now)
                        return request.Error("Тест недоступен.");
                    questions = legacy;
                }
                if (data.Answers.Count != questions.Count || data.TextAnswers.Count != questions.Count)
                    return request.Error("Число ответов не совпадает с числом вопросов.");

                for (int i = 0; i < questions.Count; i++)
                {
                    var values = data.Answers[i];
                    var question = questions[i];
                    if (values == null || data.TextAnswers[i] == null ||
                        (question.Type == QuestionTypes.Single && values.Count > 1) ||
                        values.Exists(index => index < 0 || index >= question.Options.Count) ||
                        new HashSet<int>(values).Count != values.Count)
                        return request.Error("Некорректный ответ на вопрос " + (i + 1));
                }

                result = CalculateResult(data.StudentName, data.Group, data.TestName, questions, data.Answers, data.TextAnswers);
                for (int i = 0; i < questions.Count; i++)
                {
                    var q = questions[i];
                    if (q.Type == QuestionTypes.Text ? !string.IsNullOrWhiteSpace(data.TextAnswers[i]) : data.Answers[i].Count > 0)
                        answered++;
                    var indices = new List<int>();
                    if (q.Type == QuestionTypes.Multiple) indices.AddRange(q.CorrectAnswerIndices);
                    else if (q.Type != QuestionTypes.Text) indices.Add(q.CorrectAnswerIndex);
                    graded.Add(new GradedAnswer(result.Answers[i].IsCorrect, indices, result.Answers[i].AcceptableAnswers));
                }
                result.RunId = data.RunId;
                if (data.RunId.HasValue)
                {
                    SaveRoster();
                    result.ParticipantId = session;
                }
                file = SaveResultToFile(result);
                grade = new Grade(result.Score, result.CorrectAnswers, graded);
                if (data.RunId.HasValue && _run != null)
                {
                    _run.MarkSubmitted(session);
                    _members[session] = _members[session] with { Score = result.Score, File = file };
                    _grades[session] = grade;
                    if (!_run.CanReview) grade = grade with { Answers = new List<GradedAnswer>() };
                }
                _independent.Remove(session);
            }

            SaveResultToDb(result, file);
            if (session != Guid.Empty) Monitor.Complete(connection, session, data.TestName, answered, graded.Count);
            ResultSubmitted?.Invoke(result, file);
            return request.Reply(Commands.Result, grade);
        }
    }
}
