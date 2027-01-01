using System.Net;
using System.Security.Cryptography.X509Certificates;
using Microsoft.EntityFrameworkCore;
using SkillChecker.Common.Protocol;
using SkillChecker.Data;
using SkillCheckerServer;

namespace SkillChecker.Tests
{
    public sealed partial class NetworkTests
    {
        private static async Task<Grade> SendAttemptAsync(ProtocolClient client, SubmissionAttempt attempt)
        {
            var receipt = await client.RequestAsync<SubmissionReceipt>(Commands.SubmitOnce, attempt, Commands.Result);
            receipt.Validate(attempt.Id, attempt.Work.Answers.Count);
            return receipt.Review == ReviewStatus.Available
                ? await ReviewAsync(client, attempt.Id)
                : new Grade(receipt.Score, receipt.CorrectAnswers, []);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task RepeatedAttemptAfterReconnectReturnsOneResult(bool independent)
        {
            if (independent) _server.OpenAccess(new[] { TestName });
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            var attempt = new SubmissionAttempt(Guid.NewGuid(), CorrectWork(student, null));
            int notifications = 0;
            _server.ResultSubmitted += (_, _) => Interlocked.Increment(ref notifications);
            using (var first = Connect())
            {
                await RegisterAsync(first, student);
                attempt = attempt with { Work = attempt.Work with { AttemptId = (await IndependentAsync(first)).AttemptId } };
                Assert.NotNull(attempt.Work.AttemptId);
                Assert.Equal(100, (await SendAttemptAsync(first, attempt)).Score);
            }

            _server.OpenAccess(Array.Empty<string>());
            using var restored = Connect();
            await RegisterAsync(restored, student);
            var result = await SendAttemptAsync(restored, attempt);
            Assert.Equal(100, result.Score);
            Assert.Equal(3, result.Answers.Count);
            Assert.Equal(1, notifications);
            Assert.True(Assert.Single(_server.Monitor.Snapshot()).Completed);
            using var db = new StorageContext(_server.DbPath);
            Assert.Single(db.Results);
        }

        [Fact]
        public async Task RepeatingRoomSubmissionHonorsReviewPolicyAndClosedRoom()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            using var client = Connect();
            await RegisterAsync(client, student);
            var id = (await SessionAsync(client)).State!.Id;
            var attempt = new SubmissionAttempt(Guid.NewGuid(), CorrectWork(student, id));
            await Assert.ThrowsAsync<ServerReplyException>(() => SendAttemptAsync(client, attempt));
            _server.UpdateRoom((run, now) => run.Start(now));
            Assert.Equal(3, (await QuestionsAsync(client, id)).Questions.Count);
            Assert.Empty((await SendAttemptAsync(client, attempt)).Answers);
            Assert.Empty((await SendAttemptAsync(client, attempt)).Answers);
            await Assert.ThrowsAsync<ServerReplyException>(() =>
                SendAttemptAsync(client, attempt with { Id = Guid.NewGuid() }));

            _server.UpdateRoom((run, now) => run.Finish(now));
            Assert.Equal(3, (await SendAttemptAsync(client, attempt)).Answers.Count);
            _server.CloseRoom();
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            Assert.Equal(3, (await SendAttemptAsync(client, attempt)).Answers.Count);
            Assert.Empty(_server.GetRoom()!.Members);
            using var db = new StorageContext(_server.DbPath);
            Assert.Equal(id, Assert.Single(db.Results).RunId);
        }

        [Fact]
        public async Task AttemptIdCannotConfirmChangedWorkOrAnotherParticipant()
        {
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            var attempt = new SubmissionAttempt(Guid.NewGuid(), CorrectWork(student, null));
            using var client = Connect();
            await Assert.ThrowsAsync<ServerReplyException>(() => SendAttemptAsync(client, attempt));
            await RegisterAsync(client, student);
            attempt = attempt with { Work = attempt.Work with { AttemptId = (await IndependentAsync(client)).AttemptId } };
            await Assert.ThrowsAsync<ServerReplyException>(() => SendAttemptAsync(client, attempt with { Id = Guid.Empty }));
            Assert.Equal(100, (await SendAttemptAsync(client, attempt)).Score);

            var changed = CorrectWork(student, null) with { AttemptId = attempt.Work.AttemptId };
            changed.Answers[0].Clear();
            await Assert.ThrowsAsync<ServerReplyException>(() => SendAttemptAsync(client, attempt with { Work = changed }));
            using var other = Connect();
            await RegisterAsync(other, student with { SessionId = Guid.NewGuid() });
            await Assert.ThrowsAsync<ServerReplyException>(() => SendAttemptAsync(other, attempt));
            using var db = new StorageContext(_server.DbPath);
            Assert.Equal(100, Assert.Single(db.Results).Score);
        }

        [Fact]
        public async Task RetryAfterInterruptedDatabaseWriteSavesOnlyOnce()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await RegisterAsync(client, student);
            var id = (await SessionAsync(client)).State!.Id;
            _server.UpdateRoom((run, now) => run.Start(now));
            await QuestionsAsync(client, id);
            var attempt = new SubmissionAttempt(Guid.NewGuid(), CorrectWork(student, id));
            int notifications = 0;
            _server.ResultSubmitted += (_, _) => Interlocked.Increment(ref notifications);
            using var db = new StorageContext(_server.DbPath);
            db.Database.ExecuteSqlRaw("""
                CREATE TRIGGER FailInsert BEFORE INSERT ON Results
                BEGIN SELECT RAISE(ABORT, 'Сбой записи'); END;
                """);
            await Assert.ThrowsAsync<ServerReplyException>(() => SendAttemptAsync(client, attempt));
            Assert.Empty(db.Results);
            Assert.Equal(0, notifications);
            db.Database.ExecuteSqlRaw("DROP TRIGGER FailInsert");

            var grade = await SendAttemptAsync(client, attempt);
            Assert.Equal(100, grade.Score);
            Assert.Empty(grade.Answers);
            Assert.Equal(100, (await SendAttemptAsync(client, attempt)).Score);
            Assert.Equal(1, notifications);
            Assert.Equal(id, Assert.Single(db.Results).RunId);
            Assert.Equal(attempt.Id, Assert.Single(db.Results).SubmissionId);
        }

        [Fact]
        public async Task NewServerInstanceRestoresOnlyTheSavedWork()
        {
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            var attempt = new SubmissionAttempt(Guid.NewGuid(), CorrectWork(student, null));
            using (var first = Connect())
            {
                await RegisterAsync(first, student);
                attempt = attempt with { Work = attempt.Work with { AttemptId = (await IndependentAsync(first)).AttemptId } };
                Assert.Equal(100, (await SendAttemptAsync(first, attempt)).Score);
            }
            _server.Stop();
            var restarted = new Server(0, _folder, IPAddress.Loopback);
            restarted.InitializeStorage();
            restarted.OpenAccess(Array.Empty<string>());
            restarted.Start(new X509Certificate2(_certificate));
            try
            {
                using var second = new ProtocolClient("127.0.0.1", restarted.Port,
                    restarted.CertificateFingerprint, restarted.Lesson.Code);
                await RegisterAsync(second, student);
                var grade = await SendAttemptAsync(second, attempt);
                Assert.Equal(100, grade.Score);
                Assert.Equal(Text, Assert.Single(grade.Answers[2].AcceptableAnswers));
                using var db = new StorageContext(restarted.DbPath);
                Assert.Single(db.Results);
            }
            finally
            {
                restarted.Stop();
            }
        }
    }
}
