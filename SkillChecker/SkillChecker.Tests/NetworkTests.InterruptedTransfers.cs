using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using SkillChecker.Common.Protocol;
using SkillCheckerServer;
using SkillChecker.Data;

namespace SkillChecker.Tests
{
    public sealed partial class NetworkTests
    {
        private static string RandomAnswer(int seed, int length) =>
            new Random(seed).GetString("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789", length);

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_incoming")]
        private static extern ref ConcurrentDictionary<long, Guid> Incoming(Server server);

        [Fact]
        public async Task DeadlineIsCheckedAtArrivalBeforeWaitingForServerLock()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await RegisterAsync(client, student);
            var id = (await SessionAsync(client)).State!.Id;
            _server.UpdateRoom((room, now) => room.Start(now.AddMinutes(-1)));
            await QuestionsAsync(client, id);
            Task<Grade>? submission = null;
            _server.UpdateRoom((room, now) =>
            {
                // На доставку остаются две секунды. Обработчик получит блокировку уже после срока.
                room.Finish(now.AddSeconds(-8));
                submission = SubmitAsync(client, CorrectWork(student, id));
                Assert.True(SpinWait.SpinUntil(() => Incoming(_server).Values.Contains(student.SessionId), 1500));
                Thread.Sleep(2100);
            });
            Assert.Equal(100, (await submission!).Score);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(int.MaxValue)]
        public async Task BrokenSubmissionRestartsWithoutDuplicate(int sentParts)
        {
            _server.Lesson.SetRequired(false);
            _server.OpenAccess([TestName]);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var token = timeout.Token;
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            int notifications = 0;
            var committed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _server.ResultSubmitted += (_, _) =>
            {
                Interlocked.Increment(ref notifications);
                committed.TrySetResult();
            };
            SubmissionAttempt attempt;
            using (var socket = new TcpClient())
            {
                await socket.ConnectAsync(IPAddress.Loopback, _server.Port, token);
                using var tls = await SecureChannel.ConnectAsync(socket.GetStream(), "127.0.0.1",
                    _server.CertificateFingerprint, token);
                var hello = ProtocolMessage.Request(ProtocolMessage.Hello, true);
                await hello.SendAsync(tls, token);
                Assert.True((await ProtocolMessage.ReadAsync(tls, token)).Response<bool>(hello, ProtocolMessage.Hello));
                var channel = new ProtocolChannel(tls, false);
                var ping = ProtocolMessage.Request(ProtocolMessage.Ping, student);
                await channel.SendAsync(ping, token);
                Assert.True((await channel.ReadAsync(token)).Response<bool>(ping, ProtocolMessage.Ping));
                var query = ProtocolMessage.Request(Commands.GetTest, new IndependentTest(TestName));
                await channel.SendAsync(query, token);
                var content = (await channel.ReadAsync(token)).Response<TestContent>(query, Commands.TestData);
                var work = CorrectWork(student, null) with { AttemptId = content.AttemptId };
                work.TextAnswers[2] = RandomAnswer(15, 1_800_000);
                attempt = new SubmissionAttempt(Guid.NewGuid(), work);
                var request = ProtocolMessage.Request(Commands.SubmitOnce, attempt);
                var raw = request.ToUtf8();
                var body = MessageBody.Prepare(request, raw);
                var begin = MessageTransfer.Describe(request, raw, body);
                Assert.Equal(FrameKind.Begin, begin.Kind);
                await ProtocolFramer.WriteBytesAsync(tls, begin.Encode(), token);
                var ready = TransferFrame.Decode(await ProtocolFramer.ReadBytesAsync(tls, token));
                Assert.Equal(FrameKind.Ready, ready.Kind);
                Assert.Equal(begin.Transfer, ready.Transfer);
                if (sentParts == int.MaxValue)
                {
                    _server.OpenAccess([]);
                    var notice = await channel.ReadAsync(token);
                    Assert.Equal(ProtocolMessage.SettingsChanged, notice.Type);
                }
                foreach (var part in MessageTransfer.Split(begin, body.Bytes).Take(sentParts))
                {
                    if (sentParts == int.MaxValue)
                    {
                        // Три части дольше порога «Нет связи», но каждая приходит вовремя.
                        await Task.Delay(TimeSpan.FromMilliseconds(4300), token);
                        Assert.True(Assert.Single(_server.Monitor.Snapshot()).Connected);
                    }
                    await ProtocolFramer.WriteBytesAsync(tls, part.Encode(), token);
                }
                // Закрываем соединение до чтения RECEIVED и RESULT.
                if (sentParts == int.MaxValue) await committed.Task.WaitAsync(token);
            }
            if (sentParts != int.MaxValue)
            {
                using var before = new StorageContext(_server.DbPath);
                Assert.Empty(before.Results);
            }
            using var restored = Connect();
            await RegisterAsync(restored, student);
            var receipt = await restored.RequestAsync<SubmissionReceipt>(Commands.SubmitOnce, attempt, Commands.Result, token);
            receipt.Validate(attempt.Id, 3);
            Assert.Equal(1, notifications);
            Assert.True(Assert.Single(_server.Monitor.Snapshot()).Completed);
            using var db = new StorageContext(_server.DbPath);
            Assert.Single(db.Results);
        }

        [Fact]
        [Trait("Category", "Load")]
        public async Task ConcurrentTransfersPreserveNotificationsAndEveryResult()
        {
            const int count = 8;
            var questions = _server.Library.Read(TestName);
            questions[0].Text = RandomAnswer(82, 1_600_000);
            questions[2].AcceptableAnswers.Add(RandomAnswer(57, 1_600_000));
            _server.Library.Save(TestName, questions);
            _server.OpenAccess([TestName]);
            int notifications = 0;
            _server.ResultSubmitted += (_, _) => Interlocked.Increment(ref notifications);
            var clients = Enumerable.Range(0, count).Select(_ => Connect()).ToArray();
            try
            {
                var students = Enumerable.Range(0, count).Select(i =>
                    new StudentProgress(Guid.NewGuid(), "Ученик " + i, "ИС")).ToList();
                await Task.WhenAll(clients.Select((c, i) => RegisterAsync(c, students[i])));
                var issued = await Task.WhenAll(clients.Select(IndependentAsync));
                var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                clients[0].SettingsChanged += () => changed.TrySetResult();
                var tasks = clients.Select(async (client, i) =>
                {
                    Assert.Equal(questions[0].Text, issued[i].Questions[0].Text);
                    var work = CorrectWork(students[i], null) with { AttemptId = issued[i].AttemptId };
                    work.TextAnswers[2] = RandomAnswer(i, 1_600_000);
                    var grade = await SendAttemptAsync(client, new SubmissionAttempt(Guid.NewGuid(), work));
                    Assert.Equal(66.7, grade.Score);
                    Assert.Equal(questions[2].AcceptableAnswers[1], grade.Answers[2].AcceptableAnswers[1]);
                }).ToList();
                _server.OpenAccess([]);
                await Task.WhenAll(tasks);
                await changed.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.Equal(count, notifications);
                Assert.Equal(count, _server.Monitor.Snapshot().Count(row => row.Completed && row.Progress.Answered == 3));
                using var db = new StorageContext(_server.DbPath);
                Assert.Equal(count, db.Results.Count());
            }
            finally
            {
                foreach (var client in clients) client.Dispose();
            }
        }
    }
}
