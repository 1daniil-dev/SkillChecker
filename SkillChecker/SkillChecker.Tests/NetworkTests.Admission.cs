using SkillChecker.Common.Protocol;
namespace SkillChecker.Tests
{
    public sealed partial class NetworkTests
    {
        [Fact]
        public async Task OnlyMatchingGroupCanJoinEvenWhenRoomIdIsKnown()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            var id = _server.GetRoom()!.State.Id;
            using var outsider = Connect();
            await RegisterAsync(outsider, new StudentProgress(Guid.NewGuid(), "Анна", "ИС-2"));
            await Assert.ThrowsAsync<ServerReplyException>(() => SessionAsync(outsider, id));
            Assert.Empty(_server.GetRoom()!.Members);

            using var member = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", " ис ");
            await RegisterAsync(member, student);
            Assert.Equal(id, (await SessionAsync(member)).State!.Id);
            _server.UpdateRoom((run, now) => run.Start(now));
            await Assert.ThrowsAsync<ServerReplyException>(() => QuestionsAsync(outsider, id));
            Assert.Equal(3, (await QuestionsAsync(member, id)).Questions.Count);
            Assert.Equal(student.SessionId, Assert.Single(_server.GetRoom()!.Members).Id);
        }

        [Fact]
        public async Task PreviousRoomIdDoesNotJoinReplacementRoom()
        {
            using var client = Connect();
            await RegisterAsync(client, new StudentProgress(Guid.NewGuid(), "Анна", "ИС"));
            var options = new RunOptions(TestName, "ИС", 15);
            _server.CreateRoom(options);
            var first = (await SessionAsync(client)).State!;
            _server.CloseRoom();
            Assert.Null((await SessionAsync(client)).State);

            _server.CreateRoom(options);
            await Assert.ThrowsAsync<ServerReplyException>(() => SessionAsync(client, first.Id));
            Assert.Empty(_server.GetRoom()!.Members);
            var second = (await SessionAsync(client)).State!;
            Assert.NotEqual(first.Id, second.Id);
            _server.UpdateRoom((run, now) => run.Start(now));
            await Assert.ThrowsAsync<ServerReplyException>(() => QuestionsAsync(client, first.Id));
            Assert.Equal(3, (await QuestionsAsync(client, second.Id)).Questions.Count);
        }

        [Fact]
        public async Task IndependentAccessAndRoomCannotOverwriteEachOther()
        {
            var options = new RunOptions(TestName, "ИС", 15);
            using var client = Connect();
            Task<List<TestListing>> Catalog() =>
                client.RequestAsync<List<TestListing>>(Commands.GetTests, true, Commands.TestsList);

            _server.OpenAccess(new[] { TestName });
            Assert.Throws<InvalidOperationException>(() => _server.CreateRoom(options));
            Assert.Null(_server.GetRoom());
            Assert.Single(await Catalog());

            _server.OpenAccess(Array.Empty<string>());
            _server.CreateRoom(options);
            var id = _server.GetRoom()!.State.Id;
            Assert.Throws<InvalidOperationException>(() => _server.OpenAccess(new[] { TestName }));
            Assert.Throws<InvalidOperationException>(() => _server.CreateRoom(options));
            Assert.Equal(id, _server.GetRoom()!.State.Id);
            Assert.Empty(await Catalog());
            await Assert.ThrowsAsync<ServerReplyException>(() =>
                client.RequestAsync<TestContent>(Commands.GetTest, TestName, Commands.TestData));

            _server.CloseRoom();
            Assert.Empty(await Catalog());
            _server.OpenAccess(new[] { TestName });
            Assert.Single(await Catalog());
        }

        [Fact]
        public async Task RunningRoomRejectsLeaveRemovalAndPrematureClosure()
        {
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await RegisterAsync(client, student);
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            var id = (await SessionAsync(client)).State!.Id;
            _server.UpdateRoom((run, now) => run.Start(now));

            await Assert.ThrowsAsync<ServerReplyException>(() =>
                client.RequestAsync<bool>(RunState.Leave, id, RunState.Leave));
            Assert.Throws<InvalidOperationException>(() => _server.UpdateRoom((run, _) => run.Remove(student.SessionId)));
            Assert.Throws<InvalidOperationException>(() => _server.CloseRoom());
            Assert.Equal(student.SessionId, Assert.Single(_server.GetRoom()!.Members).Id);
            Assert.Equal(RunStage.Running, (await SessionAsync(client, id)).State!.Stage);
            _server.UpdateRoom((run, now) => run.Finish(now));
            Assert.Throws<InvalidOperationException>(() => _server.CloseRoom());
            Assert.Equal(RunStage.Finished, _server.GetRoom()!.State.Stage);
        }
    }
}
