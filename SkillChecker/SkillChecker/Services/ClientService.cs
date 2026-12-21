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
        public event Action<string>? StatusChanged;
        public event Action? SettingsChanged;

        private static string PinPath(string host, int port) =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SkillChecker", "Teachers", host + "_" + port + ".sha256");

        public static bool HasSavedCertificate(DiscoveredServer server) =>
            File.Exists(PinPath(server.Host, server.Port));

        public async Task<List<TestListing>> ConnectAsync(string host, int port, Func<string, bool, bool> confirm)
        {
            Disconnect();
            string path = PinPath(host, port);
            string? known = File.Exists(path) ? File.ReadAllText(path).Trim() : null;
            try
            {
                return await OpenAsync(host, port, known ?? "");
            }
            catch (CertificateMismatchException ex)
            {
                Disconnect();
                if (!confirm(SecureChannel.Display(ex.Fingerprint), known != null))
                    throw new InvalidOperationException("Сертификат не подтверждён. Подключение отменено.");
                var tests = await OpenAsync(host, port, ex.Fingerprint);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, ex.Fingerprint);
                return tests;
            }
        }

        private Task<List<TestListing>> OpenAsync(string host, int port, string fingerprint)
        {
            var client = new ProtocolClient(host, port, fingerprint);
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

        public Task<List<TestListing>> GetTestsAsync()
        {
            return Client.RequestAsync<List<TestListing>>(Cmd.GetTests, true, Cmd.TestsList);
        }

        public async Task<TestQuestionsResult> GetTestQuestionsAsync(string name)
        {
            var content = await Client.RequestAsync<TestContent>(Cmd.GetTest, name, Cmd.TestData);
            var result = new TestQuestionsResult
            {
                TimeMinutes = content.TimeMinutes,
                IsWaiting = content.WaitUntil.HasValue,
                WaitTime = content.WaitUntil ?? DateTime.Now
            };
            foreach (var question in content.Questions)
            {
                result.Questions.Add(new Question { Type = question.Type, Text = question.Text, Options = question.Options });
            }
            return result;
        }

        public Task<Grade> SubmitAnswersAsync(Submission data)
        {
            return Client.RequestAsync<Grade>(Cmd.SubmitAnswers, data, Cmd.Result);
        }

        public void Disconnect()
        {
            _client?.Dispose();
            _client = null;
        }

        public void Dispose() => Disconnect();
    }
}
