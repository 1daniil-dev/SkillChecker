using SkillChecker.Common.Protocol;
using SkillChecker.Common.Models;
using SkillChecker.Data;
using System.Text.Json;

namespace SkillChecker.Tests
{
    public sealed partial class NetworkTests
    {
        [Fact]
        public async Task RosterKeepsLateArrivalAndExtensionWithoutAddingDuplicateRows()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15, Individual: true));
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            var late = student with { SessionId = Guid.NewGuid() };
            using var first = Connect();
            using var second = Connect();
            await RegisterAsync(first, student);
            var id = (await SessionAsync(first)).State!.Id;
            _server.UpdateRoom((run, now) => run.Start(now));
            DateTime startedAt;
            using (var initial = new StorageContext(_server.DbPath))
            {
                var run = Assert.Single(_server.Runs.All());
                startedAt = run.StartedAt;
                Assert.Equal(student.SessionId, Assert.Single(RunStore.Details(run).Participants).Id);
            }

            await RegisterAsync(second, late);
            await SessionAsync(second, id);
            _server.UpdateRoom((run, now) => run.Extend(5, now));
            await SessionAsync(second, id);
            await SubmitAsync(second, CorrectWork(late, id));
            _server.UpdateRoom((run, now) => run.Finish(now));

            using var db = new StorageContext(_server.DbPath);
            var saved = Assert.Single(_server.Runs.All());
            Assert.Equal(id, saved.Id);
            Assert.Equal(startedAt, saved.StartedAt);
            var details = RunStore.Details(saved);
            Assert.Equal(20, details.Options.Minutes);
            Assert.True(details.Options.Individual);
            Assert.Equal(3, details.Questions);
            Assert.Equal(2, details.Participants.Count);
            Assert.Contains(details.Participants, p => p.Id == student.SessionId);
            Assert.Contains(details.Participants, p => p.Id == late.SessionId);
            Assert.Equal(late.SessionId, Assert.Single(db.Results).ParticipantId);
        }

        [Fact]
        public async Task SavedWorkRetainsSessionParticipantAndAnswers()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна | И.", "ИС");
            await RegisterAsync(client, student);
            var id = (await SessionAsync(client)).State!.Id;
            _server.UpdateRoom((run, now) => run.Start(now));
            await QuestionsAsync(client, id);
            var work = CorrectWork(student, id);
            work.Answers[0].Clear();
            var grade = await SubmitAsync(client, work);
            Assert.Equal(66.7, grade.Score);

            var row = Assert.Single(_server.Works.List());
            Assert.Equal(row.SubmissionId.ToString("N"), Assert.Single(_server.GetRoom()!.Members).File);
            var result = _server.Works.Find(row.SubmissionId)!;
            Assert.Equal(student.StudentName, result.StudentName);
            Assert.Equal(id, result.RunId);
            Assert.Equal(student.SessionId, result.ParticipantId);
            Assert.Equal(grade.Score, result.Score);
            Assert.Equal(2, result.CorrectAnswers);
            Assert.Equal(3, result.TotalQuestions);
            var answers = result.Answers;
            Assert.Collection(answers,
                first => Assert.Equal(-1, first.SelectedIndex),
                second => Assert.Equal(new[] { 0, 2 }, second.SelectedIndices),
                third => Assert.Equal(Text, third.TextAnswer));
        }

        [Fact]
        public void InvalidDurationLeavesLibraryIntact()
        {
            _server.SaveTestSettings(TestName, null, 1440, true);
            Assert.Throws<ArgumentOutOfRangeException>(() => _server.SaveTestSettings(TestName, null, 1441, true));
            Assert.Equal(1440, _server.GetTestSettings()[TestName].TimeMinutes);
        }

        [Fact]
        public void ReservedScheduleNameCannotStartARoom()
        {
            Assert.Throws<ArgumentException>(() => _server.Library.Copy(TestName, "Schedule"));
            Assert.Throws<InvalidOperationException>(() => _server.CreateRoom(new RunOptions("Schedule", "ИС", 15)));
            _server.Library.Copy(TestName, "schedule_1");
            _server.CreateRoom(new RunOptions("schedule_1", "ИС", 15));
            Assert.Equal(3, _server.GetRoom()!.State.Questions);
        }

        [Fact]
        public async Task EditingSourceAfterOpeningRoomDoesNotChangeQuestionsOrGrading()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            var replacement = new[] { new Question { Text = "Другой", Options = new() { "А", "Б" }, CorrectAnswerIndex = 0 } };
            _server.Library.Save(TestName, replacement.ToList());
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await RegisterAsync(client, student);
            var id = (await SessionAsync(client)).State!.Id;
            _server.UpdateRoom((run, now) => run.Start(now));
            var content = await QuestionsAsync(client, id);
            Assert.Equal(3, content.Questions.Count);
            Assert.Equal("Один | вариант", content.Questions[0].Text);
            Assert.Equal(100, (await SubmitAsync(client, CorrectWork(student, id))).Score);

            _server.UpdateRoom((run, now) => run.Finish(now));
            _server.CloseRoom();
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            Assert.Equal(1, _server.GetRoom()!.State.Questions);
        }
    }
}
