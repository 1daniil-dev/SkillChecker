using SkillChecker.Common.Protocol;
using Microsoft.EntityFrameworkCore;
using SkillChecker.Data;
using SkillCheckerServer;
using System.Net;

namespace SkillChecker.Tests
{
    public sealed partial class NetworkTests
    {
        [Fact]
        public async Task FailedAnswerWriteLeavesRoomAttemptAvailableForRetry()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            using var client = Connect();
            await RegisterAsync(client, student);
            var id = (await SessionAsync(client)).State!.Id;
            _server.UpdateRoom((run, now) => run.Start(now));
            await QuestionsAsync(client, id);
            var work = CorrectWork(student, id);

            using var fault = new StorageContext(_server.DbPath);
            fault.Database.ExecuteSqlRaw("CREATE TRIGGER fail BEFORE INSERT ON StudentAnswers BEGIN SELECT RAISE(ABORT, 'fail'); END");
            await Assert.ThrowsAsync<ServerReplyException>(() => SubmitAsync(client, work));
            Assert.Null(Assert.Single(_server.GetRoom()!.Members).Score);
            Assert.False(Assert.Single(_server.Monitor.Snapshot()).Completed);
            using var db = new StorageContext(_server.DbPath);
            Assert.Empty(db.Results);

            fault.Database.ExecuteSqlRaw("DROP TRIGGER fail");
            Assert.Equal(100, (await SubmitAsync(client, work)).Score);
            Assert.Equal(student.SessionId, Assert.Single(db.Results).ParticipantId);
        }

        [Fact]
        public async Task RetryAfterDatabaseFailurePersistsExactlyOneWorkOnRestart()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            using var client = Connect();
            await RegisterAsync(client, student);
            var id = (await SessionAsync(client)).State!.Id;
            _server.UpdateRoom((run, now) => run.Start(now));
            await QuestionsAsync(client, id);
            var work = CorrectWork(student, id);

            using (var db = new StorageContext(_server.DbPath))
            {
                db.Database.ExecuteSqlRaw("""
                    CREATE TRIGGER FailInsert BEFORE INSERT ON Results
                    BEGIN SELECT RAISE(ABORT, 'Сбой записи'); END;
                    """);
                await Assert.ThrowsAsync<ServerReplyException>(() => SubmitAsync(client, work));
                Assert.Empty(db.Results);
                db.Database.ExecuteSqlRaw("DROP TRIGGER FailInsert");
            }

            Assert.Equal(100, (await SubmitAsync(client, work)).Score);
            _server.Stop();
            var reopened = new Server(0, _folder, IPAddress.Loopback);
            reopened.InitializeStorage();
            reopened.InitializeStorage();
            using var restored = new StorageContext(reopened.DbPath);
            var result = Assert.Single(restored.Results);
            Assert.Equal(id, result.RunId);
            Assert.Equal(student.SessionId, result.ParticipantId);
            Assert.Equal(student.StudentName, result.StudentName);
            Assert.Equal(100, result.Score);
            Assert.Equal(id, Assert.Single(restored.Runs).Id);
        }
    }
}
