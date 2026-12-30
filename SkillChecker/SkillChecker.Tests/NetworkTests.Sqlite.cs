using SkillChecker.Common.Models;
using SkillChecker.Common.Protocol;
using SkillCheckerServer;
using System.Net;

namespace SkillChecker.Tests
{
    public sealed partial class NetworkTests
    {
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
            _server.UpdateRoom((run, now) => run.Finish(now));
            Assert.Throws<InvalidOperationException>(() => _server.DeleteRun(id, 0));
            Assert.Equal("Один | вариант", _server.Works.Find(attempt.Id)!.Answers[0].QuestionText);
            _server.DeleteRun(id, 1);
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
            await client.RequestAsync<TestContent>(Commands.GetTest, TestName, Commands.TestData);
            var replacement = TestDocument.Parse("""[{"Text":"Новый вопрос","Options":["А","Б"],"CorrectAnswerIndex":0}]""");
            _server.Library.Save(TestName, replacement.Questions, replacement.ResolveSettings(null));
            var attempt = new SubmissionAttempt(Guid.NewGuid(), CorrectWork(student, null));
            Assert.Equal(100, (await SendAttemptAsync(client, attempt)).Score);
            _server.Stop();
            var next = new Server(0, _folder, IPAddress.Loopback);
            next.InitializeStorage();
            Assert.Single(next.Library.Read(TestName));
            Assert.Equal(3, next.Works.Find(attempt.Id)!.Answers.Count);
            next.Works.Delete(attempt.Id);
            next.InitializeStorage();
            Assert.Empty(next.Works.List());
            Assert.True(next.Works.IsRemoved(attempt.Id));
            Assert.Empty(Directory.GetFiles(_folder, "*.json", SearchOption.AllDirectories));
        }
    }
}
