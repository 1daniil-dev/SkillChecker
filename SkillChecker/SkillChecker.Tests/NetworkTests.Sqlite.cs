using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SkillChecker.Common.Models;
using SkillChecker.Common.Protocol;
using SkillChecker.Data;
using SkillCheckerServer;
using System.Net;

namespace SkillChecker.Tests
{
    public sealed partial class NetworkTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task DeletedWorkStopsOfferingReviewOnlyAfterSuccessfulDeletion(bool clearHistory)
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            using var first = Connect();
            using var second = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            var other = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await RegisterAsync(first, student);
            await RegisterAsync(second, other);
            var run = (await SessionAsync(first)).State!.Id;
            await SessionAsync(second, run);
            _server.UpdateRoom((room, now) => room.Start(now));
            await QuestionsAsync(first, run);
            await QuestionsAsync(second, run);
            var attempt = new SubmissionAttempt(Guid.NewGuid(), CorrectWork(student, run));
            await SendAttemptAsync(first, attempt);
            var secondAttempt = new SubmissionAttempt(Guid.NewGuid(), CorrectWork(other, run));
            await SendAttemptAsync(second, secondAttempt);
            _server.UpdateRoom((room, now) => room.Finish(now));
            _server.CloseRoom();

            void Delete()
            {
                if (clearHistory) _server.ClearHistory();
                else _server.DeleteWork(attempt.Id);
            }

            using var db = new StorageContext(_server.DbPath);
            db.Database.ExecuteSqlRaw("CREATE TRIGGER fail BEFORE DELETE ON Results BEGIN SELECT RAISE(ABORT, 'fail'); END");
            Assert.Throws<SqliteException>(Delete);
            Assert.Equal(2, _server.Works.List().Count);
            Assert.NotNull(await ReviewAsync(first, attempt.Id));
            Assert.NotNull(await ReviewAsync(second, secondAttempt.Id));

            db.Database.ExecuteSqlRaw("DROP TRIGGER fail");
            Delete();
            Assert.Equal(clearHistory ? 0 : 1, _server.Works.List().Count);
            await Assert.ThrowsAsync<ServerReplyException>(() => ReviewAsync(first, attempt.Id));
            if (clearHistory)
                await Assert.ThrowsAsync<ServerReplyException>(() => ReviewAsync(second, secondAttempt.Id));
            else
                Assert.NotNull(await ReviewAsync(second, secondAttempt.Id));
            await Assert.ThrowsAsync<ServerReplyException>(() => SendAttemptAsync(first, attempt));
        }

        [Fact]
        public async Task ArchivedVersionRemainsReadableUntilRunDeletion()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await RegisterAsync(client, student);
            var id = (await SessionAsync(client)).State!.Id;
            _server.UpdateRoom((run, now) => run.Start(now));
            await QuestionsAsync(client, id);
            _server.ArchiveTest(TestName);
            var attempt = new SubmissionAttempt(Guid.NewGuid(), CorrectWork(student, id));
            Assert.Equal(100, (await SendAttemptAsync(client, attempt)).Score);
            Assert.Throws<InvalidOperationException>(() => _server.DeleteRun(id, 1));
            Assert.Throws<InvalidOperationException>(() => _server.DeleteWork(attempt.Id));
            Assert.Throws<InvalidOperationException>(_server.ClearHistory);
            _server.UpdateRoom((run, now) => run.Finish(now));
            Assert.Throws<InvalidOperationException>(() => _server.DeleteRun(id, 0));
            Assert.Equal("Один | вариант", _server.Works.Find(attempt.Id)!.Answers[0].QuestionText);
            _server.DeleteRun(id, 1);
            await Assert.ThrowsAsync<ServerReplyException>(() => ReviewAsync(client, attempt.Id));
            Assert.Empty(_server.Runs.All());
            Assert.Empty(_server.Works.List());
            await Assert.ThrowsAsync<ServerReplyException>(() => SendAttemptAsync(client, attempt));
            Assert.Empty(_server.Works.List());
        }

        [Fact]
        public async Task IndependentWorkSurvivesTestReplacementAndRestartUntilDeleted()
        {
            _server.OpenAccess([TestName]);
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await RegisterAsync(client, student);
            var content = await IndependentAsync(client);
            var replacement = TestDocument.Parse("""[{"Text":"Новый вопрос","Options":["А","Б"],"CorrectAnswerIndex":0}]""");
            _server.Library.Save(TestName, replacement.Questions, replacement.ResolveSettings(null));
            var attempt = new SubmissionAttempt(Guid.NewGuid(), CorrectWork(student, null) with { AttemptId = content.AttemptId });
            Assert.Equal(100, (await SendAttemptAsync(client, attempt)).Score);
            _server.Stop();
            var next = new Server(0, _folder, IPAddress.Loopback);
            next.InitializeStorage();
            Assert.Single(next.Library.Read(TestName));
            Assert.Equal(3, next.Works.Find(attempt.Id)!.Answers.Count);
            next.DeleteWork(attempt.Id);
            next.InitializeStorage();
            Assert.Empty(next.Works.List());
            Assert.True(next.Works.IsRemoved(attempt.Id));
            Assert.Empty(Directory.GetFiles(_folder, "*.json", SearchOption.AllDirectories));
        }
    }
}
