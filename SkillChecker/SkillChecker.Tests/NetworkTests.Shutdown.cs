using SkillChecker.Common.Protocol;

namespace SkillChecker.Tests
{
    public sealed partial class NetworkTests
    {
        [Fact]
        public async Task ShutdownCheckAllowsLastSubmissionAndExcludesRemovedParticipants()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            using var first = Connect();
            using var second = Connect();
            var anna = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            var ivan = new StudentProgress(Guid.NewGuid(), "Иван", "ИС");
            await RegisterAsync(first, anna);
            await RegisterAsync(second, ivan);
            var id = (await SessionAsync(first)).State!.Id;
            await SessionAsync(second);
            _server.UpdateRoom((run, _) => run.Remove(ivan.SessionId));
            Assert.Equal(1, _server.GetShutdownStatus()!.Participants);
            _server.UpdateRoom((run, now) => run.Start(now));
            await QuestionsAsync(first, id);
            _server.UpdateRoom((run, now) => run.Finish(now));
            Assert.Equal(RunStage.Finished, _server.GetShutdownStatus()!.Stage);
            Assert.Equal(100, (await SubmitAsync(first, CorrectWork(anna, id))).Score);
            Assert.Null(_server.GetShutdownStatus());
        }

        [Fact]
        public async Task ExpiredDeliveryWindowDoesNotBlockShutdown()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            using var client = Connect();
            await RegisterAsync(client, new StudentProgress(Guid.NewGuid(), "Анна", "ИС"));
            await SessionAsync(client);
            _server.UpdateRoom((run, now) =>
            {
                run.Start(now.AddMinutes(-1));
                run.Finish(now.AddSeconds(-11));
            });
            Assert.Null(_server.GetShutdownStatus());
            _server.CloseRoom();
        }

        [Fact]
        public async Task NewRoomDoesNotHideEarlierIndependentWork()
        {
            _server.OpenAccess(new[] { TestName });
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await RegisterAsync(client, student);
            await client.RequestAsync<TestContent>(Commands.GetTest, TestName, Commands.TestData);
            _server.OpenAccess(Array.Empty<string>());
            _server.CreateRoom(new RunOptions(TestName, "ИС-2", 15));
            var status = _server.GetShutdownStatus()!;
            Assert.Equal("ИС-2", status.Room!.Group);
            Assert.Equal(1, status.IndependentAttempts);
            Assert.Equal(0, status.OpenTests);
            Assert.Equal(100, (await SubmitAsync(client, CorrectWork(student, null))).Score);
            Assert.Equal(0, _server.GetShutdownStatus()!.IndependentAttempts);
        }
    }
}
