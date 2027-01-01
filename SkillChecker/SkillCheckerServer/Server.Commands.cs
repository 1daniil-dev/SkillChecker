using SkillChecker.Common.Models;
using SkillChecker.Common.Protocol;

namespace SkillCheckerServer
{
    public partial class Server
    {
        private readonly Dictionary<Guid, IndependentAttempt> _independent = new();

        private async Task CleanupAttemptsAsync(CancellationToken token)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
            try
            {
                while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
                    RemoveExpiredAttempts(DateTimeOffset.UtcNow, Environment.TickCount64);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        }

        private void RemoveExpiredAttempts(DateTimeOffset now, long timestamp)
        {
            lock (_stateLock)
            {
                ExpireGrants(now);
                foreach (var entry in _independent)
                    if ((entry.Value.IsExpired(now) || !Monitor.IsRetained(entry.Key, timestamp)) && !_incoming.Values.Contains(entry.Key))
                        _independent.Remove(entry.Key);
            }
        }

        private ProtocolMessage ProcessCommand(ProtocolMessage request, long connection, Guid session, DateTimeOffset receivedAt)
        {
            if (request.Type == ProtocolMessage.Hello || request.Type == ProtocolMessage.Ping)
                return request.Reply(request.Type, true);

            if (SeparateReview && request.Type == Commands.GetReview)
                return Review(request, connection, session);

            if (request.Type == Commands.SubmitOnce)
            {
                var attempt = request.Body<SubmissionAttempt>();
                if (attempt.Id == Guid.Empty || attempt.Work == null)
                    return request.Error("Не указана работа или её идентификатор.");
                return Submit(request, attempt.Work, connection, session, receivedAt, attempt.Id);
            }

            if (request.Type == Commands.SubmitAnswers)
                return Submit(request, request.Body<Submission>(), connection, session, receivedAt);

            lock (_stateLock)
            {
                if (request.Type == Commands.Remaining)
                {
                    if (Monitor.Find(connection, session) == null ||
                        !_independent.TryGetValue(session, out var currentAttempt) || currentAttempt.Id != request.Body<Guid>())
                        return request.Error("Попытка недоступна.");
                    return request.Reply(Commands.Remaining, currentAttempt.RemainingSeconds(DateTimeOffset.UtcNow) ?? -1);
                }
                if (request.Type == Commands.AbandonAttempt)
                {
                    if (Monitor.Find(connection, session) == null)
                        return request.Error("Подключитесь к преподавателю.");
                    var id = request.Body<Guid>();
                    bool found = _independent.TryGetValue(session, out var current) && current.Id == id;
                    if (found) _independent.Remove(session);
                    return request.Reply(Commands.AbandonAttempt, found);
                }
                if (request.Type is RunState.Command or RunState.Leave) return SessionStatus(request, connection, session);
                if (request.Type == Commands.GetTest && request.Payload.ValueKind == System.Text.Json.JsonValueKind.Object)
                    return SessionQuestions(request, connection, session);
                var catalog = Library.Settings();
                if (request.Type == Commands.GetTests)
                {
                    var tests = new List<TestListing>();
                    foreach (string name in catalog.Keys)
                    {
                        catalog.TryGetValue(name, out var settings);
                        if (!TestSettings.IsValidDuration(settings?.TimeMinutes ?? 0)) continue;
                        if (_run == null && (_access?.Contains(name) ?? settings?.Visible != false))
                            tests.Add(new TestListing(name, _access == null ? settings?.StartTime : null, settings?.TimeMinutes ?? 0));
                    }
                    return request.Reply(Commands.TestsList, tests);
                }

                if (request.Type != Commands.GetTest)
                    return request.Error("Неизвестная команда.");

                string testName = request.Body<string>();
                var issuedAt = DateTimeOffset.UtcNow;
                if (_independent.TryGetValue(session, out var active) && !active.IsExpired(issuedAt))
                {
                    if (Monitor.Find(connection, session) == null || request.TrackAttempt != active.RequiresId)
                        return request.Error("Попытка недоступна.");
                    if (active.Test == testName)
                    {
                        if (!active.RequiresId && (_run != null || _access?.Contains(testName) != true))
                            return request.Error("Тест недоступен.");
                        if (active.RemainingSeconds(issuedAt) == 0) return request.Error("Время тестирования истекло.");
                        return AttemptQuestions(request, active, issuedAt);
                    }
                    // Старые клиенты не сообщают об отказе при выборе другого теста.
                    if (active.RequiresId) return request.Error("Сначала завершите начатый тест.");
                }
                if (request.ResumeOnly) return request.Error("Исходная попытка больше недоступна.");
                catalog.TryGetValue(testName, out var config);
                if (!TestSettings.IsValidDuration(config?.TimeMinutes ?? 0))
                    return request.Error("Некорректная длительность теста. Обратитесь к преподавателю.");
                if (_run != null || config == null || !(_access?.Contains(testName) ?? config?.Visible != false))
                    return request.Error("Тест недоступен.");

                var questions = Library.Read(testName);
                CheckDistribution(testName, questions);
                var views = new List<QuestionView>();
                DateTime? waitUntil = _access == null && config?.StartTime > DateTime.Now ? config.StartTime : null;
                if (waitUntil == null)
                {
                    if (_access != null)
                    {
                        if (Monitor.Find(connection, session) == null) return request.Error("Подключитесь к преподавателю.");
                        var started = new IndependentAttempt(testName, questions, config?.TimeMinutes ?? 0, issuedAt)
                        {
                            RequiresId = request.TrackAttempt
                        };
                        _independent[session] = started;
                        return AttemptQuestions(request, started, issuedAt);
                    }
                    foreach (Question question in questions)
                    {
                        views.Add(new QuestionView { Text = question.Text, Type = question.Type, Options = question.Options });
                    }
                }
                return request.Reply(Commands.TestData, new TestContent(views, waitUntil, config?.TimeMinutes ?? 0, SupportsSubmissionRecovery: true));
            }
        }

        private static ProtocolMessage AttemptQuestions(ProtocolMessage request, IndependentAttempt attempt, DateTimeOffset now)
        {
            var views = attempt.Questions.ConvertAll(q =>
                new QuestionView { Text = q.Text, Type = q.Type, Options = q.Options });
            return request.Reply(Commands.TestData, new TestContent(views, null, attempt.Minutes, SupportsSubmissionRecovery: true)
            {
                AttemptId = attempt.RequiresId ? attempt.Id : null,
                SecondsLeft = attempt.RemainingSeconds(now)
            });
        }
    }
}
