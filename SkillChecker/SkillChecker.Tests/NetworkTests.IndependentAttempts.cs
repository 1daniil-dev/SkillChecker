using SkillChecker.Common.Protocol;
using SkillChecker.Data;

namespace SkillChecker.Tests
{
    public sealed partial class NetworkTests
    {
        private static Task<TestContent> IndependentAsync(ProtocolClient client) =>
            client.RequestAsync<TestContent>(Commands.GetTest, new IndependentTest(TestName), Commands.TestData);

        private static Task<bool> AbandonAsync(ProtocolClient client, Guid id) =>
            client.RequestAsync<bool>(Commands.AbandonAttempt, id, Commands.AbandonAttempt);

        [Fact]
        public async Task RepeatedRequestKeepsOriginalQuestionsAndDeadlineAfterReconnect()
        {
            _server.OpenAccess(new[] { TestName });
            _server.SaveTestSettings(TestName, null, 30, true);
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            TestContent original;
            using (var first = Connect())
            {
                await RegisterAsync(first, student);
                original = await IndependentAsync(first);
                Assert.NotNull(original.AttemptId);
                Assert.Equal(1800, original.SecondsLeft);
            }

            _server.SaveTestSettings(TestName, null, 60, true);
            File.WriteAllText(Path.Combine(_server.TestsFolderPath, TestName + ".json"),
                """[{"Text":"Замена","Options":["А","Б"],"CorrectAnswerIndex":0}]""");
            _server.LoadAllTests();
            await Task.Delay(1100);
            using var restored = Connect();
            await RegisterAsync(restored, student);
            var repeated = await IndependentAsync(restored);
            Assert.Equal(original.AttemptId, repeated.AttemptId);
            Assert.Equal(30, repeated.TimeMinutes);
            Assert.InRange(repeated.SecondsLeft!.Value, 1, 1799);
            Assert.Equal(original.Questions.Select(q => q.Text), repeated.Questions.Select(q => q.Text));
            _server.OpenAccess(Array.Empty<string>());
            Assert.Equal(original.AttemptId, (await IndependentAsync(restored)).AttemptId);
            var work = CorrectWork(student, null) with { AttemptId = original.AttemptId };
            var attempt = new SubmissionAttempt(Guid.NewGuid(), work);
            Assert.Equal(100, (await SendAttemptAsync(restored, attempt)).Score);
            Assert.Equal(100, (await SendAttemptAsync(restored, attempt)).Score);
            await Assert.ThrowsAsync<ServerReplyException>(() => IndependentAsync(restored));
            using var db = new AppDbContext(_server.DbPath);
            Assert.Single(db.Results);
        }

        [Fact]
        public async Task StaleOrForeignRequestsCannotEndAnotherAttempt()
        {
            _server.OpenAccess(new[] { TestName });
            using var client = Connect();
            using var other = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await RegisterAsync(client, student);
            await RegisterAsync(other, student with { SessionId = Guid.NewGuid() });
            var old = (await IndependentAsync(client)).AttemptId!.Value;
            Assert.True(await AbandonAsync(client, old));
            var current = (await IndependentAsync(client)).AttemptId!.Value;
            Assert.NotEqual(old, current);
            Assert.False(await AbandonAsync(client, old));
            Assert.False(await AbandonAsync(other, current));
            var work = CorrectWork(student, null);
            await Assert.ThrowsAsync<ServerReplyException>(() => SubmitAsync(client, work));
            await Assert.ThrowsAsync<ServerReplyException>(() => SubmitAsync(client, work with { AttemptId = old }));
            await Assert.ThrowsAsync<ServerReplyException>(() => SubmitAsync(other, work with { AttemptId = current }));
            Assert.Equal(current, (await IndependentAsync(client)).AttemptId);
            Assert.Equal(100, (await SubmitAsync(client, work with { AttemptId = current })).Score);
        }

        [Fact]
        public async Task RoomSubmissionDoesNotRemoveEarlierIndependentAttempt()
        {
            _server.OpenAccess(new[] { TestName });
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await RegisterAsync(client, student);
            var independent = await IndependentAsync(client);
            _server.OpenAccess(Array.Empty<string>());
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            var room = (await SessionAsync(client)).State!.Id;
            _server.UpdateRoom((run, now) => run.Start(now));
            await SubmitAsync(client, CorrectWork(student, room));
            Assert.Equal(1, _server.GetShutdownStatus()!.IndependentAttempts);
            Assert.True(await AbandonAsync(client, independent.AttemptId!.Value));
        }

        [Fact]
        public void IndependentRequestKeepsLegacyStringPayload()
        {
            var message = ProtocolMessage.Request(Commands.GetTest, new IndependentTest(TestName));
            Assert.Equal(TestName, message.Body<string>());
            Assert.True(message.TrackAttempt);
            Assert.False(ProtocolMessage.Request(Commands.GetTest, TestName).TrackAttempt);
        }
    }
}
