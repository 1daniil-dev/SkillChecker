using SkillChecker.Common.Protocol;

namespace SkillChecker.Tests
{
    public sealed partial class NetworkTests
    {
        private static Task<Grade> ReviewAsync(ProtocolClient client, Guid id) =>
            client.RequestAsync<Grade>(Commands.GetReview, id, Commands.Review);

        [Fact]
        public async Task GradeIsConfirmedBeforeReviewAndReviewRequiresOwner()
        {
            _server.SeparateReview = true;
            _server.OpenAccess([TestName]);
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await RegisterAsync(client, student);
            var attempt = await IndependentAsync(client);
            var work = CorrectWork(student, null) with { AttemptId = attempt.AttemptId };
            var sending = new SubmissionAttempt(Guid.NewGuid(), work);
            var receipt = await client.RequestAsync<SubmissionReceipt>(Commands.SubmitOnce, sending, Commands.Result);
            receipt.Validate(sending.Id, 3);
            Assert.Equal(ReviewStatus.Available, receipt.Review);
            Assert.Equal(100, receipt.Score);
            using var other = Connect();
            await RegisterAsync(other, student with { SessionId = Guid.NewGuid() });
            await Assert.ThrowsAsync<ServerReplyException>(() => ReviewAsync(other, sending.Id));
            Assert.Equal(3, (await ReviewAsync(client, sending.Id)).Answers.Count);
            _server.DeleteWork(sending.Id);
            await Assert.ThrowsAsync<ServerReplyException>(() => ReviewAsync(client, sending.Id));
        }

        [Fact]
        public async Task DeferredReviewIsProtectedEvenWithKnownSubmissionId()
        {
            _server.SeparateReview = true;
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await RegisterAsync(client, student);
            var run = (await SessionAsync(client)).State!.Id;
            _server.UpdateRoom((room, now) => room.Start(now));
            await QuestionsAsync(client, run);
            var attempt = new SubmissionAttempt(Guid.NewGuid(), CorrectWork(student, run));
            var receipt = await client.RequestAsync<SubmissionReceipt>(Commands.SubmitOnce, attempt, Commands.Result);
            Assert.Equal(ReviewStatus.Pending, receipt.Review);
            await Assert.ThrowsAsync<ServerReplyException>(() => ReviewAsync(client, attempt.Id));
            _server.UpdateRoom((room, now) => room.Finish(now));
            _server.CloseRoom();
            Assert.Null((await SessionAsync(client, run)).Review);
            Assert.Equal(3, (await ReviewAsync(client, attempt.Id)).Answers.Count);
        }
    }
}
