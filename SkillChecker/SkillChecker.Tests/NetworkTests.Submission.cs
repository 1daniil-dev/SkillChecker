using SkillChecker.Common.Protocol;
using SkillChecker.Data;

namespace SkillChecker.Tests
{
    public sealed partial class NetworkTests
    {
        private static Submission CorrectWork(StudentProgress student, Guid? id) =>
            new Submission(student.StudentName, student.Group, TestName,
                new() { new() { 1 }, new() { 0, 2 }, new() }, new() { "", "", Text }, id);

        private static Task<Grade> SubmitAsync(ProtocolClient client, Submission work) =>
            client.RequestAsync<Grade>(Commands.SubmitAnswers, work, Commands.Result);

        [Fact]
        public async Task RejectedSubmissionsLeaveAttemptAndStorageIntact()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await RegisterAsync(client, student);
            var id = (await SessionAsync(client)).State!.Id;
            var work = CorrectWork(student, id);
            await Assert.ThrowsAsync<ServerReplyException>(() => SubmitAsync(client, work));
            _server.UpdateRoom((run, now) => run.Start(now));
            await QuestionsAsync(client, id);

            var invalid = new[]
            {
                work with { StudentName = "Иван" },
                work with { Group = "Другая" },
                work with { TestName = "Другой" },
                work with { RunId = null },
                work with { RunId = Guid.NewGuid() },
                work with { Answers = new() { new(), new() } },
                work with { TextAnswers = new() { "", "", "", "" } },
                work with { TextAnswers = new() { "", "", null! } },
                work with { Answers = new() { null!, new(), new() } },
                work with { Answers = new() { new() { 0, 1 }, new(), new() } },
                work with { Answers = new() { new(), new() { 2, 2 }, new() } },
                work with { Answers = new() { new(), new() { -1 }, new() } },
                work with { Answers = new() { new(), new() { 3 }, new() } }
            };
            foreach (var attempt in invalid)
                await Assert.ThrowsAsync<ServerReplyException>(() => SubmitAsync(client, attempt));

            Assert.Null(Assert.Single(_server.GetRoom()!.Members).Score);
            Assert.False(Assert.Single(_server.Monitor.Snapshot()).Completed);
            using var db = new AppDbContext(_server.DbPath);
            Assert.Empty(db.Results);
            if (Directory.Exists(_server.ResultsFolderPath))
                Assert.Empty(Directory.GetFiles(_server.ResultsFolderPath, "*.json"));

            Assert.Equal(100, (await SubmitAsync(client, work)).Score);
            await Assert.ThrowsAsync<ServerReplyException>(() => SubmitAsync(client, work));
            await Assert.ThrowsAsync<ServerReplyException>(() => QuestionsAsync(client, id));
            Assert.Equal(student.SessionId, Assert.Single(db.Results).ParticipantId);
            Assert.Single(Directory.GetFiles(_server.ResultsFolderPath, "*.json"));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ReviewFollowsTeacherPolicyWithoutLosingSkippedAnswers(bool immediate)
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15, ImmediateReview: immediate));
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await RegisterAsync(client, student);
            var id = (await SessionAsync(client)).State!.Id;
            _server.UpdateRoom((run, now) => run.Start(now));
            await QuestionsAsync(client, id);
            var work = CorrectWork(student, id);
            work.Answers[0].Clear();
            work.Answers[1].Reverse();
            work.TextAnswers[2] = "   ";
            var grade = await SubmitAsync(client, work);
            Assert.Equal(33.3, grade.Score);
            Assert.Equal(1, grade.CorrectAnswers);
            Assert.Equal(immediate ? 3 : 0, grade.Answers.Count);
            var live = await SessionAsync(client, id);
            Assert.Equal(immediate, live.State!.CanReview);
            Assert.Equal(immediate, live.Review != null);
            Assert.Equal(1, Assert.Single(_server.Monitor.Snapshot()).Progress.Answered);

            _server.UpdateRoom((run, now) => run.Finish(now));
            var review = (await SessionAsync(client, id)).Review!;
            Assert.Collection(review.Answers,
                first => Assert.False(first.IsCorrect),
                second => Assert.True(second.IsCorrect),
                third => Assert.Equal(Text, Assert.Single(third.AcceptableAnswers)));
        }

        [Fact]
        public async Task IndependentWorkRequiresStartedAttemptButAllowsEmptyAnswers()
        {
            _server.OpenAccess(new[] { TestName });
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await RegisterAsync(client, student);
            var work = new Submission(student.StudentName, student.Group, TestName,
                new() { new(), new(), new() }, new() { "", "", "" });
            await Assert.ThrowsAsync<ServerReplyException>(() => SubmitAsync(client, work));
            await client.RequestAsync<TestContent>(Commands.GetTest, TestName, Commands.TestData);
            var grade = await SubmitAsync(client, work);

            Assert.Equal(0, grade.Score);
            Assert.Equal(0, grade.CorrectAnswers);
            Assert.Equal(3, grade.Answers.Count);
            Assert.All(grade.Answers, answer => Assert.False(answer.IsCorrect));
            var row = Assert.Single(_server.Monitor.Snapshot());
            Assert.True(row.Completed);
            Assert.Equal(0, row.Progress.Answered);
            using var db = new AppDbContext(_server.DbPath);
            Assert.Null(Assert.Single(db.Results).RunId);
        }
    }
}
