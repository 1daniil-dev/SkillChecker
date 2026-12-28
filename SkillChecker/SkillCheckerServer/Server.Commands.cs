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

            if (request.Type == Commands.SubmitOnce)
            {
                var attempt = request.Body<SubmissionAttempt>();
                if (attempt.Id == Guid.Empty || attempt.Work == null)
                    return request.Error("Не указана работа или её идентификатор.");
                return Submit(request, attempt.Work, connection, session, attempt.Id);
            }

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
                        if (!TestSettings.IsValidDuration(settings?.TimeMinutes ?? 0)) continue;
                        if (_run == null && (_access?.Contains(name) ?? settings?.Visible != false))
                            tests.Add(new TestListing(name, _access == null ? settings?.StartTime : null, settings?.TimeMinutes ?? 0));
                    }
                    return request.Reply(Commands.TestsList, tests);
                }

                if (request.Type != Commands.GetTest)
                    return request.Error("Неизвестная команда.");

                string testName = request.Body<string>();
                _testSettings.TryGetValue(testName, out var config);
                if (!TestSettings.IsValidDuration(config?.TimeMinutes ?? 0))
                    return request.Error("Некорректная длительность теста. Обратитесь к преподавателю.");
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
                return request.Reply(Commands.TestData, new TestContent(views, waitUntil, config?.TimeMinutes ?? 0, SupportsSubmissionRecovery: true));
            }
        }
    }
}
