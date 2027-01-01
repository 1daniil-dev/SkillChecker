using SkillChecker.Common.Protocol;

namespace SkillChecker.Tests
{
    public sealed partial class NetworkTests
    {
        [Fact]
        public async Task ResumingLargeTestPreservesAttemptAndDeadline()
        {
            _server.UseTransfers = true;
            _server.SeparateReview = true;
            var bytes = new byte[900_000];
            new Random(41).NextBytes(bytes);
            var questions = _server.Library.Read(TestName);
            string text = Convert.ToBase64String(bytes);
            questions[0].Text = text;
            _server.Library.Save(TestName, questions);
            _server.OpenAccess([TestName]);
            using var client = Connect();
            client.UseTransfers = true;
            await RegisterAsync(client, new StudentProgress(Guid.NewGuid(), "Анна", "ИС"));
            Task<TestContent> Resume() => client.RequestAsync<TestContent>(Commands.GetTest,
                new IndependentTest(TestName, ResumeOnly: true), Commands.TestData);
            await Assert.ThrowsAsync<ServerReplyException>(Resume);
            var initial = await IndependentAsync(client);
            Assert.NotNull(initial.AttemptId);
            Assert.Equal(text, initial.Questions[0].Text);
            var retry = await Resume();
            Assert.Equal(initial.AttemptId, retry.AttemptId);
            Assert.Equal(text, retry.Questions[0].Text);
            int left = await client.RequestAsync<int>(Commands.Remaining, initial.AttemptId.Value, Commands.Remaining);
            Assert.True(left <= (initial.SecondsLeft ?? -1));
            await Assert.ThrowsAsync<ServerReplyException>(() =>
                client.RequestAsync<int>(Commands.Remaining, Guid.NewGuid(), Commands.Remaining));
        }
    }
}
