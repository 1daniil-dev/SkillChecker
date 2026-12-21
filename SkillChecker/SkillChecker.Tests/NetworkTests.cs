using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using SkillChecker.Common.Models;
using SkillChecker.Common.Protocol;
using SkillChecker.Data;
using SkillCheckerServer;

namespace SkillChecker.Tests
{
    public sealed class NetworkTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("SkillChecker-").FullName;
        private readonly X509Certificate2 _certificate = SecureChannel.CreateCertificate();
        private readonly Server _server;
        private const string TestName = "Проверка";
        private const string Text = "Ответ | 1,2;3";

        public NetworkTests()
        {
            _server = new Server(0, _folder, IPAddress.Loopback);
            Directory.CreateDirectory(_server.TestsFolderPath);
            var questions = new List<Question>
            {
                new Question { Text = "Один | вариант", Options = new List<string> { "А", "Б" }, CorrectAnswerIndex = 1 },
                new Question { Text = "Несколько", Type = QuestionTypes.Multiple,
                    Options = new List<string> { "А", "Б", "В" }, CorrectAnswerIndices = new List<int> { 0, 2 } },
                new Question { Text = "Текст", Type = QuestionTypes.Text, AcceptableAnswers = new List<string> { Text } }
            };
            File.WriteAllText(Path.Combine(_server.TestsFolderPath, TestName + ".json"), JsonSerializer.Serialize(questions));
            _server.InitializeStorage();
            _server.Start(new X509Certificate2(_certificate));
        }

        private ProtocolClient Connect() => new ProtocolClient("127.0.0.1", _server.Port, _server.CertificateFingerprint);

        [Fact]
        public async Task ThirtyClients_FetchAndSubmitConcurrently()
        {
            var clients = new List<ProtocolClient>();
            try
            {
                for (int i = 0; i < 30; i++) clients.Add(Connect());
                var requests = clients.Select(c => c.RequestAsync<TestContent>(Commands.GetTest, TestName, Commands.TestData));
                foreach (var test in await Task.WhenAll(requests))
                {
                    Assert.Equal(3, test.Questions.Count);
                    Assert.Equal("Один | вариант", test.Questions[0].Text);
                    Assert.DoesNotContain(Text, JsonSerializer.Serialize(test));
                }

                var data = new Submission("Анна | Петрова", "ИС-31", TestName,
                    new List<List<int>> { new List<int> { 1 }, new List<int> { 0, 2 }, new List<int>() },
                    new List<string> { "", "", Text });
                var submissions = clients.Select(c => c.RequestAsync<Grade>(Commands.SubmitAnswers, data, Commands.Result));
                foreach (var result in await Task.WhenAll(submissions))
                {
                    Assert.Equal(100, result.Score);
                    Assert.Equal(new[] { 0, 2 }, result.Answers[1].CorrectIndices);
                }
                Assert.Equal(30, Directory.GetFiles(_server.ResultsFolderPath, "*.json").Length);
                using var db = new AppDbContext(_server.DbPath);
                Assert.Equal(30, db.Results.Count(row => row.StudentName == data.StudentName && row.Score == 100));
            }
            finally
            {
                foreach (var client in clients) client.Dispose();
            }
        }

        [Fact]
        public async Task ScheduleAndErrors_KeepChannelUsable()
        {
            using var client = Connect();
            _server.SaveTestSettings(TestName, null, 0, false);
            Assert.Empty(await client.RequestAsync<List<TestListing>>(Commands.GetTests, true, Commands.TestsList));
            await Assert.ThrowsAsync<ServerReplyException>(() => client.RequestAsync<TestContent>(Commands.GetTest, TestName, Commands.TestData));
            _server.SaveTestSettings(TestName, DateTime.Now.AddHours(1), 15, true);
            var waiting = await client.RequestAsync<TestContent>(Commands.GetTest, TestName, Commands.TestData);
            Assert.Empty(waiting.Questions);
            Assert.NotNull(waiting.WaitUntil);
            Assert.Equal(15, waiting.TimeMinutes);
        }

        [Fact]
        public async Task SettingsChanged_ArrivesWithoutClientPoll()
        {
            using var client = Connect();
            var notified = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            client.SettingsChanged += () => notified.TrySetResult();
            await client.RequestAsync<List<TestListing>>(Commands.GetTests, true, Commands.TestsList);
            _server.SaveTestSettings(TestName, null, 0, false);
            await notified.Task.WaitAsync(TimeSpan.FromSeconds(4));
            Assert.Empty(await client.RequestAsync<List<TestListing>>(Commands.GetTests, true, Commands.TestsList));
        }

        [Fact]
        public async Task Heartbeat_ReconnectsAfterServerRestart()
        {
            int port = _server.Port;
            using var client = Connect();
            var restored = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var lost = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await client.RequestAsync<List<TestListing>>(Commands.GetTests, true, Commands.TestsList);
            client.StatusChanged += status =>
            {
                if (status.Length == 0) restored.TrySetResult();
                else lost.TrySetResult();
            };
            _server.Stop();
            await lost.Task.WaitAsync(TimeSpan.FromSeconds(25));
            var restarted = new Server(port, _folder, IPAddress.Loopback);
            restarted.InitializeStorage();
            restarted.Start(new X509Certificate2(_certificate));
            try
            {
                await restored.Task.WaitAsync(TimeSpan.FromSeconds(25));
                Assert.Single(await client.RequestAsync<List<TestListing>>(Commands.GetTests, true, Commands.TestsList));
            }
            finally
            {
                restarted.Stop();
            }
        }

        public void Dispose()
        {
            _server.Stop();
            _certificate.Dispose();
            using var connection = new SqliteConnection("Data Source=" + _server.DbPath);
            SqliteConnection.ClearPool(connection);
            Directory.Delete(_folder, true);
        }
    }
}
