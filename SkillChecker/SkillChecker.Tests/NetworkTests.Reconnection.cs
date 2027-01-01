using SkillChecker.Common.Protocol;
using SkillChecker.Data;

namespace SkillChecker.Tests
{
    public sealed partial class NetworkTests
    {
        [Fact]
        public async Task ReconnectRestoresMemberWhenLateEntryIsClosed()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15, AllowLate: false));
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            RunState before;
            using (var first = Connect())
            {
                await RegisterAsync(first, student);
                await SessionAsync(first);
                _server.UpdateRoom((run, now) => run.Start(now));
                before = (await SessionAsync(first)).State!;
                await QuestionsAsync(first, before.Id);
            }

            using var newcomer = Connect();
            await RegisterAsync(newcomer, student with { SessionId = Guid.NewGuid() });
            await Assert.ThrowsAsync<ServerReplyException>(() => SessionAsync(newcomer, before.Id));

            using var restored = Connect();
            await RegisterAsync(restored, student);
            var after = (await SessionAsync(restored, before.Id)).State!;
            Assert.Equal(before.Id, after.Id);
            Assert.Equal(RunStage.Running, after.Stage);
            Assert.InRange(after.SecondsLeft!.Value, 1, before.SecondsLeft!.Value);
            Assert.Equal(student.SessionId, Assert.Single(_server.GetRoom()!.Members).Id);
            Assert.Equal(3, (await QuestionsAsync(restored, before.Id)).Questions.Count);
            Assert.Equal(100, (await SubmitAsync(restored, CorrectWork(student, before.Id))).Score);
        }

        [Fact]
        public async Task TeacherExclusionSurvivesReconnectOnlyForCurrentRoom()
        {
            var options = new RunOptions(TestName, "ИС", 15);
            _server.CreateRoom(options);
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            using (var first = Connect())
            {
                await RegisterAsync(first, student);
                await SessionAsync(first);
                _server.UpdateRoom((run, _) => run.Remove(student.SessionId));
            }

            using var restored = Connect();
            await RegisterAsync(restored, student);
            await Assert.ThrowsAsync<ServerReplyException>(() => SessionAsync(restored));
            Assert.Empty(_server.GetRoom()!.Members);
            _server.CloseRoom();
            _server.CreateRoom(options);
            Assert.Equal(RunStage.Waiting, (await SessionAsync(restored)).State!.Stage);
            Assert.Equal(student.SessionId, Assert.Single(_server.GetRoom()!.Members).Id);
        }

        [Fact]
        public async Task ReconnectAfterSubmissionRestoresReviewWithoutDuplicatingWork()
        {
            var options = new RunOptions(TestName, "ИС", 15);
            _server.CreateRoom(options);
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            Guid id;
            Guid submission = Guid.NewGuid();
            using (var first = Connect())
            {
                await RegisterAsync(first, student);
                id = (await SessionAsync(first)).State!.Id;
                _server.UpdateRoom((run, now) => run.Start(now));
                await QuestionsAsync(first, id);
                Assert.Empty((await SendAttemptAsync(first, new SubmissionAttempt(submission, CorrectWork(student, id)))).Answers);
            }

            using var restored = Connect();
            await RegisterAsync(restored, student);
            Assert.False((await SessionAsync(restored, id)).State!.CanReview);
            await Assert.ThrowsAsync<ServerReplyException>(() => ReviewAsync(restored, submission));
            await Assert.ThrowsAsync<ServerReplyException>(() => SubmitAsync(restored, CorrectWork(student, id)));
            _server.UpdateRoom((run, now) => run.Finish(now));
            _server.CloseRoom();
            _server.CreateRoom(options);

            using var reader = Connect();
            await RegisterAsync(reader, student);
            var saved = await SessionAsync(reader, id);
            Assert.Equal(id, saved.State!.Id);
            Assert.Equal(RunStage.Finished, saved.State.Stage);
            var review = await ReviewAsync(reader, submission);
            Assert.Equal(100, review.Score);
            Assert.Equal(3, review.Answers.Count);
            Assert.Empty(_server.GetRoom()!.Members);

            using var other = Connect();
            await RegisterAsync(other, student with { SessionId = Guid.NewGuid() });
            await Assert.ThrowsAsync<ServerReplyException>(() => SessionAsync(other, id));
            await Assert.ThrowsAsync<ServerReplyException>(() => ReviewAsync(other, submission));
            using var db = new StorageContext(_server.DbPath);
            Assert.Equal(id, Assert.Single(db.Results).RunId);
        }
    }
}
