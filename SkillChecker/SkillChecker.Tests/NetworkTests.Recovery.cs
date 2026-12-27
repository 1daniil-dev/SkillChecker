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
        public async Task FailedFileWriteLeavesRoomAttemptAvailableForRetry()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            using var client = Connect();
            await RegisterAsync(client, student);
            var id = (await SessionAsync(client)).State!.Id;
            _server.UpdateRoom((run, now) => run.Start(now));
            await QuestionsAsync(client, id);
            var work = CorrectWork(student, id);

            // Файл на месте каталога результатов имитирует недоступное хранилище.
            File.WriteAllText(_server.ResultsFolderPath, "занято");
            await Assert.ThrowsAsync<ServerReplyException>(() => SubmitAsync(client, work));
            Assert.Null(Assert.Single(_server.GetRoom()!.Members).Score);
            Assert.False(Assert.Single(_server.Monitor.Snapshot()).Completed);
            using var db = new AppDbContext(_server.DbPath);
            Assert.Empty(db.Results);

            File.Delete(_server.ResultsFolderPath);
            Assert.Equal(100, (await SubmitAsync(client, work)).Score);
            Assert.Equal(student.SessionId, Assert.Single(db.Results).ParticipantId);
            Assert.Single(Directory.GetFiles(_server.ResultsFolderPath, "*.json"));
        }

        [Fact]
        public async Task DatabaseWriteFailureRecoversExactlyOneWorkOnRestart()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            using var client = Connect();
            await RegisterAsync(client, student);
            var id = (await SessionAsync(client)).State!.Id;
            _server.UpdateRoom((run, now) => run.Start(now));
            await QuestionsAsync(client, id);
            var work = CorrectWork(student, id);

            using (var db = new AppDbContext(_server.DbPath))
            {
                db.Database.ExecuteSqlRaw("""
                    CREATE TRIGGER FailInsert BEFORE INSERT ON Results
                    BEGIN SELECT RAISE(ABORT, 'Сбой записи'); END;
                    """);
                await Assert.ThrowsAsync<ServerReplyException>(() => SubmitAsync(client, work));
                Assert.Empty(db.Results);
                db.Database.ExecuteSqlRaw("DROP TRIGGER FailInsert");
            }

            var file = Assert.Single(Directory.GetFiles(_server.ResultsFolderPath, "*.json"));
            _server.Stop();
            var reopened = new Server(0, _folder, IPAddress.Loopback);
            reopened.InitializeStorage();
            reopened.InitializeStorage();

            using var restored = new AppDbContext(reopened.DbPath);
            var result = Assert.Single(restored.Results);
            Assert.Equal(Path.GetFileName(file), result.SourceFile);
            Assert.Equal(id, result.RunId);
            Assert.Equal(student.SessionId, result.ParticipantId);
            Assert.Equal(student.StudentName, result.StudentName);
            Assert.Equal(100, result.Score);
            Assert.Equal(id, Assert.Single(restored.Runs).Id);
        }
    }
}
