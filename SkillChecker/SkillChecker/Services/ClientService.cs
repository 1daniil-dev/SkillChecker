using System.IO;
using Cmd = SkillChecker.Common.Protocol.Commands;
using SkillChecker.Common.Models;
using SkillChecker.Common.Protocol;
using SkillChecker.Models;

namespace SkillChecker.Services
{
    public sealed class ClientService : IDisposable
    {
        private ProtocolClient? _client;
        public bool SupportsSubmissionRecovery { get; private set; }
        public event Action<string>? StatusChanged;
        public event Action? SettingsChanged;

        private static string PinPath(string host, int port) =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SkillChecker", "Teachers", host + "_" + port + ".sha256");

        public async Task<List<TestListing>> ConnectAsync(string host, int port, string? code)
        {
            Disconnect();
            string path = PinPath(host, port);
            string? known = File.Exists(path) ? File.ReadAllText(path).Trim() : null;
            try
            {
                return await OpenAsync(host, port, known ?? "", code);
            }
            catch (CertificateMismatchException ex)
            {
                Disconnect();
                if (known != null)
                    throw new InvalidOperationException("Сертификат преподавателя изменился. Вход заблокирован. Уточните адрес у преподавателя.");
                var tests = await OpenAsync(host, port, ex.Fingerprint, code);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                using var writer = new StreamWriter(file);
                writer.Write(ex.Fingerprint);
                return tests;
            }
        }

        private Task<List<TestListing>> OpenAsync(string host, int port, string fingerprint, string? code)
        {
            var client = new ProtocolClient(host, port, fingerprint, code);
            _client = client;
            client.StatusChanged += status =>
            {
                if (client == _client) StatusChanged?.Invoke(status);
            };
            client.SettingsChanged += () =>
            {
                if (client == _client) SettingsChanged?.Invoke();
            };
            return GetTestsAsync();
        }

        private ProtocolClient Client => _client ?? throw new InvalidOperationException("Подключитесь к преподавателю.");

        public void SetProgress(StudentProgress progress) => _client?.SetProgress(progress);

        public Task RegisterAsync(StudentProgress progress)
        {
            Client.SetProgress(progress);
            return Client.RequestAsync<bool>(ProtocolMessage.Ping, progress, ProtocolMessage.Ping);
        }

        public Task<List<TestListing>> GetTestsAsync()
        {
            return Client.RequestAsync<List<TestListing>>(Cmd.GetTests, true, Cmd.TestsList);
        }

        public Task<SessionReply> SessionAsync(Guid id) =>
            Client.RequestAsync<SessionReply>(RunState.Command, id, RunState.Command);

        public Task LeaveAsync(Guid id) =>
            Client.RequestAsync<bool>(RunState.Leave, id, RunState.Leave);

        public async Task AbandonAttemptAsync(Guid attemptId)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await Client.RequestAsync<bool>(Cmd.AbandonAttempt, attemptId, Cmd.AbandonAttempt, timeout.Token);
        }

        public async Task<TestQuestionsResult> GetTestQuestionsAsync(string name, Guid? runId = null)
        {
            object selection = runId.HasValue ? new SessionTest(runId.Value, name) : new IndependentTest(name);
            var client = Client;
            long started = Environment.TickCount64;
            TestContent content;
            try
            {
                content = await client.RequestAsync<TestContent>(Cmd.GetTest, selection, Cmd.TestData);
            }
            catch (Exception ex) when (client.UseTransfers && client == _client &&
                ex is IOException or System.Net.Sockets.SocketException or OperationCanceledException or TimeoutException)
            {
                if (!runId.HasValue) selection = new IndependentTest(name, ResumeOnly: true);
                content = await client.RequestAsync<TestContent>(Cmd.GetTest, selection, Cmd.TestData);
            }

            if (client.UseTransfers && !content.WaitUntil.HasValue && Environment.TickCount64 - started >= 1000)
            {
                if (runId.HasValue)
                {
                    var room = await client.RequestAsync<SessionReply>(RunState.Command, runId.Value, RunState.Command);
                    if (room.State?.Id != runId || room.State.Stage != RunStage.Running)
                        throw new ServerReplyException("Тестирование завершено.");
                    content = content with { SecondsLeft = room.State.SecondsLeft };
                }
                else if (content.AttemptId is Guid id)
                {
                    int left = await client.RequestAsync<int>(Cmd.Remaining, id, Cmd.Remaining);
                    content = content with { SecondsLeft = left < 0 ? null : left };
                }
                if (content.SecondsLeft == 0) throw new ServerReplyException("Время тестирования истекло.");
            }
            SupportsSubmissionRecovery = content.SupportsSubmissionRecovery;
            var result = new TestQuestionsResult
            {
                TimeMinutes = content.TimeMinutes,
                AttemptId = content.AttemptId,
                SecondsLeft = content.SecondsLeft,
                IsWaiting = content.WaitUntil.HasValue,
                WaitTime = content.WaitUntil ?? DateTime.Now
            };
            foreach (var question in content.Questions)
            {
                result.Questions.Add(new Question { Type = question.Type, Text = question.Text, Options = question.Options });
            }
            return result;
        }

        public Task<SubmissionReceipt> SubmitForReceiptAsync(SubmissionAttempt attempt) =>
            Client.RequestAsync<SubmissionReceipt>(Cmd.SubmitOnce, attempt, Cmd.Result);

        public Task<Grade> ReviewAsync(Guid submissionId) =>
            Client.RequestAsync<Grade>(Cmd.GetReview, submissionId, Cmd.Review);

        public Task<Grade> SubmitAnswersAsync(SubmissionAttempt attempt)
        {
            return SupportsSubmissionRecovery
                ? Client.RequestAsync<Grade>(Cmd.SubmitOnce, attempt, Cmd.Result)
                : Client.RequestAsync<Grade>(Cmd.SubmitAnswers, attempt.Work, Cmd.Result);
        }

        public void Disconnect()
        {
            SupportsSubmissionRecovery = false;
            _client?.Dispose();
            _client = null;
        }

        public void Dispose() => Disconnect();
    }
}
