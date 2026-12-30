using SkillChecker.Common.Protocol;
using SkillChecker.Data;

namespace SkillChecker.Tests
{
    public sealed partial class NetworkTests
    {
        [Theory]
        [InlineData(30)]
        [InlineData(50)]
        [InlineData(60)]
        [InlineData(100)]
        [Trait("Category", "Load")]
        public async Task ConcurrentRoomPreservesProgressAndEverySubmittedWork(int count)
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 30, AllowLate: false));
            var id = _server.GetRoom()!.State.Id;
            var students = Enumerable.Range(1, count)
                .Select(i => new StudentProgress(Guid.NewGuid(), "Ученик " + i, "ИС")).ToArray();
            var clients = students.Select(_ => Connect()).ToArray();
            var indices = Enumerable.Range(0, count).ToArray();
            try
            {
                foreach (var batch in indices.Chunk(10))
                {
                    await Task.WhenAll(batch.Select(async i =>
                    {
                        await RegisterAsync(clients[i], students[i]);
                        Assert.Equal(RunStage.Waiting, (await SessionAsync(clients[i], id)).State!.Stage);
                    }));
                }

                Assert.Equal(count, _server.GetRoom()!.Members.Count);
                Assert.Equal(count, _server.Monitor.Snapshot().Count(row => row.Connected));
                _server.UpdateRoom((run, now) => run.Start(now));
                await Task.WhenAll(indices.Select(async i =>
                {
                    var client = clients[i];
                    var questions = await QuestionsAsync(client, id);
                    Assert.Equal(3, questions.Questions.Count);
                    var progress = students[i] with
                    {
                        Stage = StudentStage.Testing, TestName = TestName, Answered = i % 4, Total = 3
                    };
                    await RegisterAsync(client, progress);
                }));

                var live = _server.Monitor.Snapshot().ToDictionary(row => row.Progress.SessionId);
                Assert.Equal(count, live.Count);
                foreach (int i in indices)
                    Assert.Equal(i % 4, live[students[i].SessionId].Progress.Answered);

                var submissions = Task.WhenAll(indices.Select(async i =>
                {
                    var work = CorrectWork(students[i], id);
                    if (i % 2 == 0) work.Answers[0].Clear();
                    var attempt = new SubmissionAttempt(Guid.NewGuid(), work);
                    var grade = await SendAttemptAsync(clients[i], attempt);
                    var confirmation = await SendAttemptAsync(clients[i], attempt);
                    Assert.Equal(grade.Score, confirmation.Score);
                    Assert.Empty(confirmation.Answers);
                    Assert.Equal(i % 2 == 0 ? 66.7 : 100, grade.Score);
                    Assert.Empty(grade.Answers);
                }));
                while (!submissions.IsCompleted)
                {
                    var history = _server.Works.List();
                    Assert.Equal(history.Count, history.Select(w => w.SubmissionId).Distinct().Count());
                    await Task.WhenAny(submissions, Task.Delay(50));
                }
                await submissions;
                _server.UpdateRoom((run, now) => run.Finish(now));
                _server.CloseRoom();

                Assert.Equal(count, _server.Monitor.Snapshot().Count(row => row.Completed));
                using var db = new StorageContext(_server.DbPath);
                var run = Assert.Single(_server.Runs.All());
                Assert.Equal(id, run.Id);
                Assert.Equal(count, RunStore.Details(run).Participants.Count);
                var works = db.Results.ToDictionary(row => row.ParticipantId!.Value);
                Assert.Equal(count, works.Count);
                Assert.Equal(count * 3, db.StudentAnswers.Count());
                Assert.Equal(count * 2 + count / 2, db.SelectedOptions.Count());
                foreach (int i in indices)
                {
                    var work = works[students[i].SessionId];
                    Assert.Equal(id, work.RunId);
                    Assert.Equal(students[i].StudentName, work.StudentName);
                    Assert.Equal(i % 2 == 0 ? 66.7 : 100, work.Score);
                    Assert.NotEqual(Guid.Empty, work.SubmissionId);
                }
            }
            finally
            {
                foreach (var client in clients) client.Dispose();
            }
        }
    }
}
