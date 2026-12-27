using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using SkillChecker.Common.Models;
using SkillChecker.Common.Protocol;
using SkillChecker.Data;
using SkillCheckerServer;

namespace SkillChecker.Tests
{
    public sealed partial class NetworkTests : IDisposable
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

        private ProtocolClient Connect() => new ProtocolClient("127.0.0.1", _server.Port, _server.CertificateFingerprint, _server.Lesson.Code);

        private static async Task RegisterAsync(ProtocolClient client, StudentProgress student)
        {
            client.SetProgress(student);
            Assert.True(await client.RequestAsync<bool>(ProtocolMessage.Ping, student, ProtocolMessage.Ping));
        }

        private static Task<SessionReply> SessionAsync(ProtocolClient client, Guid id = default) =>
            client.RequestAsync<SessionReply>(RunState.Command, id, RunState.Command);

        private static Task<TestContent> QuestionsAsync(ProtocolClient client, Guid id) =>
            client.RequestAsync<TestContent>(Commands.GetTest, new SessionTest(id, TestName), Commands.TestData);

        [Fact]
        public async Task ClosingIndependentAccessAllowsOnlyPreviouslyStartedWork()
        {
            _server.OpenAccess(new[] { TestName });
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await client.RequestAsync<bool>(ProtocolMessage.Ping, student, ProtocolMessage.Ping);
            var catalog = await client.RequestAsync<List<TestListing>>(Commands.GetTests, true, Commands.TestsList);
            Assert.Single(catalog);
            await client.RequestAsync<TestContent>(Commands.GetTest, TestName, Commands.TestData);
            _server.OpenAccess(Array.Empty<string>());
            await Assert.ThrowsAsync<ServerReplyException>(() => client.RequestAsync<TestContent>(Commands.GetTest, TestName, Commands.TestData));
            var data = new Submission(student.StudentName, student.Group, TestName,
                new List<List<int>> { new() { 1 }, new() { 0, 2 }, new() }, new List<string> { "", "", Text });
            var grade = await client.RequestAsync<Grade>(Commands.SubmitAnswers, data, Commands.Result);
            Assert.Equal(100, grade.Score);
            await Assert.ThrowsAsync<ServerReplyException>(() => client.RequestAsync<Grade>(Commands.SubmitAnswers, data, Commands.Result));
        }

        [Fact]
        public async Task RoomRequiresOnlineStudentAndKeepsRosterWithoutGrades()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            Assert.Throws<InvalidOperationException>(() => _server.UpdateRoom((run, now) => run.Start(now)));
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await client.RequestAsync<bool>(ProtocolMessage.Ping, student, ProtocolMessage.Ping);
            var room = await client.RequestAsync<SessionReply>(RunState.Command, Guid.Empty, RunState.Command);
            _server.UpdateRoom((run, now) => run.Start(now));
            _server.UpdateRoom((run, now) => run.Finish(now));
            Assert.True(_server.GetRoom()!.State.StoppedEarly);
            using var db = new AppDbContext(_server.DbPath);
            var saved = db.Runs.Single();
            Assert.Equal(room.State!.Id, saved.Id);
            Assert.Equal(student.SessionId, Assert.Single(saved.ReadDetails().Participants).Id);
            Assert.Empty(db.Results);
        }

        [Fact]
        public async Task StudentCanLeaveWaitingRoom()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await client.RequestAsync<bool>(ProtocolMessage.Ping, student, ProtocolMessage.Ping);
            var room = await client.RequestAsync<SessionReply>(RunState.Command, Guid.Empty, RunState.Command);
            Assert.Single(_server.GetRoom()!.Members);
            await client.RequestAsync<bool>(RunState.Leave, room.State!.Id, RunState.Leave);
            Assert.Empty(_server.GetRoom()!.Members);
            await Assert.ThrowsAsync<ServerReplyException>(() => client.RequestAsync<SessionReply>(RunState.Command, room.State.Id, RunState.Command));
        }

        [Fact]
        public async Task ThirtyStudentsWaitStartSubmitAndReviewTogether()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 30));
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var review = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            int waiting = 0, finished = 0;
            RoomSnapshot? report = null;

            async Task TakeTest(int number)
            {
                using var client = Connect();
                var student = new StudentProgress(Guid.NewGuid(), "Ученик " + number, "ИС");
                client.SetProgress(student);
                await client.RequestAsync<bool>(ProtocolMessage.Ping, student, ProtocolMessage.Ping);
                Task<SessionReply> State() => client.RequestAsync<SessionReply>(RunState.Command, true, RunState.Command);
                var room = (await State()).State!;
                Assert.Equal(RunStage.Waiting, room.Stage);
                var test = new SessionTest(room.Id, TestName);
                await Assert.ThrowsAsync<ServerReplyException>(() => client.RequestAsync<TestContent>(Commands.GetTest, test, Commands.TestData));
                if (Interlocked.Increment(ref waiting) == 30)
                {
                    _server.UpdateRoom((run, now) => run.Start(now));
                    ready.SetResult();
                }
                await ready.Task.WaitAsync(TimeSpan.FromSeconds(30));
                var content = await client.RequestAsync<TestContent>(Commands.GetTest, test, Commands.TestData);
                Assert.Equal(3, content.Questions.Count);
                var data = new Submission(student.StudentName, student.Group, TestName,
                    new List<List<int>> { new() { 1 }, new() { 0, 2 }, new() }, new List<string> { "", "", Text }, room.Id);
                var result = await client.RequestAsync<Grade>(Commands.SubmitAnswers, data, Commands.Result);
                Assert.Empty(result.Answers);
                Assert.Equal(100, result.Score);
                if (Interlocked.Increment(ref finished) == 30)
                {
                    _server.UpdateRoom((run, now) => run.Finish(now));
                    report = _server.GetRoom();
                    _server.CloseRoom();
                    _server.CreateRoom(new RunOptions(TestName, "ИС", 10));
                    review.SetResult();
                }
                await review.Task.WaitAsync(TimeSpan.FromSeconds(30));
                Assert.Equal(3, (await State()).Review!.Answers.Count);
                await Assert.ThrowsAsync<ServerReplyException>(() => client.RequestAsync<Grade>(Commands.SubmitAnswers, data, Commands.Result));
            }

            await Task.WhenAll(Enumerable.Range(1, 30).Select(TakeTest));
            var snapshot = report!;
            Assert.Empty(_server.GetRoom()!.Members);
            Assert.Equal(30, snapshot.Members.Count);
            using var db = new AppDbContext(_server.DbPath);
            Assert.Equal(30, db.Results.Count(x => x.RunId == snapshot.State.Id));
            var roster = db.Runs.Single(r => r.Id == snapshot.State.Id).ReadDetails();
            Assert.Equal(30, roster.Participants.Count);
            var ids = db.Results.Select(row => row.ParticipantId).ToList();
            Assert.All(roster.Participants, p => Assert.Contains(p.Id, ids));
        }

        [Fact]
        public async Task LessonRequiresValidCodeAndBlocksDowngrade()
        {
            string code = _server.Lesson.Code!;
            Assert.Matches("^[0-9]{6}$", code);
            using var missing = new ProtocolClient("127.0.0.1", _server.Port, _server.CertificateFingerprint);
            await Assert.ThrowsAsync<ServerReplyException>(() => missing.RequestAsync<bool>(ProtocolMessage.Ping, true, ProtocolMessage.Ping));
            using var bad = new ProtocolClient("127.0.0.1", _server.Port, _server.CertificateFingerprint,
                code == "123456" ? "000000" : "123456");
            await Assert.ThrowsAsync<ProtocolException>(() => bad.RequestAsync<bool>(ProtocolMessage.Ping, true, ProtocolMessage.Ping));
            using var valid = Connect();
            Assert.True(await valid.RequestAsync<bool>(ProtocolMessage.Ping, true, ProtocolMessage.Ping));
            using var requiresCode = Connect();
            _server.Lesson.SetRequired(false);
            await Assert.ThrowsAsync<ServerReplyException>(() => requiresCode.RequestAsync<bool>(ProtocolMessage.Ping, true, ProtocolMessage.Ping));
            Assert.True(await missing.RequestAsync<bool>(ProtocolMessage.Ping, true, ProtocolMessage.Ping));
        }

        [Fact]
        public async Task LessonLimitsFailedAttempts()
        {
            string wrong = _server.Lesson.Code == "000000" ? "999999" : "000000";
            for (int i = 0; i < 5; i++)
            {
                using var bad = new ProtocolClient("127.0.0.1", _server.Port, _server.CertificateFingerprint, wrong);
                await Assert.ThrowsAsync<ProtocolException>(() => bad.RequestAsync<bool>(ProtocolMessage.Ping, true, ProtocolMessage.Ping));
            }
            using var client = Connect();
            var error = await Assert.ThrowsAsync<ServerReplyException>(() => client.RequestAsync<bool>(ProtocolMessage.Ping, true, ProtocolMessage.Ping));
            Assert.Contains("попыток", error.Message);
        }

        [Fact]
        public async Task ProgressTracksChangesAndReconnectionWithoutDuplicateRows()
        {
            var progress = new StudentProgress(Guid.NewGuid(), "Анна", "ИС-31");
            using var first = Connect();
            using var second = Connect();
            async Task Report(ProtocolClient client, StudentProgress state)
            {
                Assert.True(await client.RequestAsync<bool>(ProtocolMessage.Ping, state, ProtocolMessage.Ping));
            }
            await Report(first, progress);
            Assert.True(Assert.Single(_server.Monitor.Snapshot()).Connected);
            progress = progress with { Stage = StudentStage.Testing, TestName = TestName, Total = 3, Answered = 2, SecondsLeft = 120 };
            await Report(first, progress);
            Assert.Equal(2, Assert.Single(_server.Monitor.Snapshot()).Progress.Answered);
            await Report(second, progress with { Answered = 1 });
            first.Dispose();
            await Task.Delay(100);
            var active = Assert.Single(_server.Monitor.Snapshot());
            Assert.True(active.Connected);
            Assert.Equal(1, active.Progress.Answered);
            second.Dispose();
            for (int i = 0; i < 100 && _server.Monitor.Snapshot()[0].Connected; i++) await Task.Delay(20);
            Assert.False(Assert.Single(_server.Monitor.Snapshot()).Connected);
            using var restored = Connect();
            restored.SetProgress(progress);
            await restored.RequestAsync<List<TestListing>>(Commands.GetTests, true, Commands.TestsList);
            Assert.True(Assert.Single(_server.Monitor.Snapshot()).Connected);
            var work = new Submission("Анна", "ИС-31", TestName, new() { new() { 1 }, new(), new() }, new() { "", "", " " });
            await restored.RequestAsync<Grade>(Commands.SubmitAnswers, work, Commands.Result);
            var done = Assert.Single(_server.Monitor.Snapshot());
            Assert.True(done.Completed);
            Assert.Equal(1, done.Progress.Answered);
            Assert.Null(done.Progress.SecondsLeft);
        }

        [Fact]
        public async Task InvalidProgressDoesNotCreateRows()
        {
            using var client = Connect();
            var invalid = new StudentProgress(Guid.NewGuid(), "Анна", "ИС-31", StudentStage.Testing, TestName, 4, 3);
            await Assert.ThrowsAsync<ServerReplyException>(() => client.RequestAsync<bool>(ProtocolMessage.Ping, invalid, ProtocolMessage.Ping));
            Assert.Empty(_server.Monitor.Snapshot());
        }

        [Fact]
        public async Task ThirtyClients_FetchAndSubmitConcurrently()
        {
            var clients = new List<ProtocolClient>();
            try
            {
                for (int i = 0; i < 30; i++) clients.Add(Connect());
                foreach (var client in clients)
                    client.SetProgress(new StudentProgress(Guid.NewGuid(), "Анна | Петрова", "ИС-31"));
                var requests = clients.Select(c => c.RequestAsync<TestContent>(Commands.GetTest, TestName, Commands.TestData));
                foreach (var test in await Task.WhenAll(requests))
                {
                    Assert.Equal(3, test.Questions.Count);
                    Assert.Equal("Один | вариант", test.Questions[0].Text);
                    Assert.DoesNotContain(Text, JsonSerializer.Serialize(test));
                }

                Assert.Equal(30, _server.Monitor.Snapshot().Count(row => row.Connected));
                var data = new Submission("Анна | Петрова", "ИС-31", TestName,
                    new List<List<int>> { new List<int> { 1 }, new List<int> { 0, 2 }, new List<int>() },
                    new List<string> { "", "", Text });
                var submissions = clients.Select(c => c.RequestAsync<Grade>(Commands.SubmitAnswers, data, Commands.Result));
                foreach (var result in await Task.WhenAll(submissions))
                {
                    Assert.Equal(100, result.Score);
                    Assert.Equal(new[] { 0, 2 }, result.Answers[1].CorrectIndices);
                }
                Assert.Equal(30, _server.Monitor.Snapshot().Count(row => row.Completed && row.Progress.Answered == 3));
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
        public async Task Plaintext_IsRejectedWithoutSendingCatalog()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, _server.Port, timeout.Token);
            var transport = client.GetStream();
            await ProtocolFramer.WriteFrameAsync(transport, Commands.GetTests, timeout.Token);
            try
            {
                var response = new byte[128];
                int count = await transport.ReadAsync(response, timeout.Token);
                Assert.True(count == 0 || response[0] == 21);
            }
            catch (IOException ex) when (ex.InnerException is SocketException)
            {
            }
        }

        [Fact]
        public async Task UnsupportedVersion_ReturnsErrorWithMatchingId()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var socket = new TcpClient();
            await socket.ConnectAsync(IPAddress.Loopback, _server.Port, timeout.Token);
            using var tls = await SecureChannel.ConnectAsync(socket.GetStream(), "127.0.0.1",
                _server.CertificateFingerprint, timeout.Token);
            var hello = ProtocolMessage.Request(ProtocolMessage.Hello, true) with { Version = 1 };
            await hello.SendAsync(tls, timeout.Token);
            var error = await ProtocolMessage.ReadAsync(tls, timeout.Token);
            Assert.Equal(Commands.Error, error.Type);
            Assert.Equal(hello.RequestId, error.RequestId);
            Assert.Equal(ProtocolMessage.CurrentVersion, error.Version);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Heartbeat_RequiresOriginalCertificateAfterRestart(bool sameCertificate)
        {
            _server.Lesson.SetRequired(false);
            int port = _server.Port;
            using var client = Connect();
            var restored = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var blocked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var lost = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await client.RequestAsync<List<TestListing>>(Commands.GetTests, true, Commands.TestsList);
            client.StatusChanged += status =>
            {
                if (status.Length == 0) restored.TrySetResult();
                else if (status.Contains("Сертификат")) blocked.TrySetResult();
                else lost.TrySetResult();
            };
            _server.Stop();
            await lost.Task.WaitAsync(TimeSpan.FromSeconds(25));
            var restarted = new Server(port, _folder, IPAddress.Loopback);
            restarted.InitializeStorage();
            restarted.Lesson.SetRequired(false);
            restarted.Start(sameCertificate ? new X509Certificate2(_certificate) : SecureChannel.CreateCertificate());
            try
            {
                if (!sameCertificate)
                {
                    await blocked.Task.WaitAsync(TimeSpan.FromSeconds(25));
                    Assert.False(restored.Task.IsCompleted);
                    await Assert.ThrowsAsync<CertificateMismatchException>(() =>
                        client.RequestAsync<List<TestListing>>(Commands.GetTests, true, Commands.TestsList));
                    return;
                }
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
