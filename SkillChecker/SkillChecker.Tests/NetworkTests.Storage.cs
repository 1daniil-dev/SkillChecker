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
            using (var initial = new AppDbContext(_server.DbPath))
            {
                var run = Assert.Single(initial.Runs);
                startedAt = run.StartedAt;
                Assert.Equal(student.SessionId, Assert.Single(run.ReadDetails().Participants).Id);
            }

            await RegisterAsync(second, late);
            await SessionAsync(second, id);
            _server.UpdateRoom((run, now) => run.Extend(5, now));
            await SessionAsync(second, id);
            await SubmitAsync(second, CorrectWork(late, id));
            _server.UpdateRoom((run, now) => run.Finish(now));

            using var db = new AppDbContext(_server.DbPath);
            var saved = Assert.Single(db.Runs);
            Assert.Equal(id, saved.Id);
            Assert.Equal(startedAt, saved.StartedAt);
            var details = saved.ReadDetails();
            Assert.Equal(20, details.Options.Minutes);
            Assert.True(details.Options.Individual);
            Assert.Equal(3, details.Questions);
            Assert.Equal(2, details.Participants.Count);
            Assert.Contains(details.Participants, p => p.Id == student.SessionId);
            Assert.Contains(details.Participants, p => p.Id == late.SessionId);
            Assert.Equal(late.SessionId, Assert.Single(db.Results).ParticipantId);
        }

        [Fact]
        public async Task RestoredJsonWorkRetainsSessionParticipantAndAnswers()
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

            var file = Assert.Single(Directory.GetFiles(_server.ResultsFolderPath, "*.json"));
            var json = JsonSerializer.Deserialize<TestResult>(File.ReadAllText(file))!;
            Assert.Equal(id, json.RunId);
            Assert.Equal(student.SessionId, json.ParticipantId);
            Assert.Equal(student.StudentName, json.StudentName);
            Assert.Equal(grade.Score, json.Score);
            Assert.Equal(Path.GetFileName(file), Assert.Single(_server.GetRoom()!.Members).File);

            using (var db = new AppDbContext(_server.DbPath))
            {
                var row = Assert.Single(db.Results);
                Assert.Equal(Path.GetFileName(file), row.SourceFile);
                db.Results.Remove(row);
                db.SaveChanges();
            }
            ResultImporter.ImportMissing(_server.DbPath, _server.ResultsFolderPath);
            ResultImporter.ImportMissing(_server.DbPath, _server.ResultsFolderPath);

            using var restored = new AppDbContext(_server.DbPath);
            var result = Assert.Single(restored.Results);
            Assert.Equal(id, result.RunId);
            Assert.Equal(student.SessionId, result.ParticipantId);
            Assert.Equal(grade.Score, result.Score);
            Assert.Equal(2, result.CorrectAnswers);
            Assert.Equal(3, result.TotalQuestions);
            var answers = JsonSerializer.Deserialize<List<StudentAnswer>>(result.AnswersJson)!;
            Assert.Collection(answers,
                first => Assert.Equal(-1, first.SelectedIndex),
                second => Assert.Equal(new[] { 0, 2 }, second.SelectedIndices),
                third => Assert.Equal(Text, third.TextAnswer));
        }

        [Fact]
        public async Task OutOfRangeLegacyDurationBlocksIndependentAccessUntilCorrected()
        {
            string path = Path.Combine(_server.TestsFolderPath, "test_settings.json");
            string original = """{"Проверка":{"TimeMinutes":1441}}""";
            File.WriteAllText(path, original);
            _server.OpenAccess(new[] { TestName });
            using var client = Connect();
            await RegisterAsync(client, new StudentProgress(Guid.NewGuid(), "Анна", "ИС"));
            var catalog = await client.RequestAsync<List<TestListing>>(Commands.GetTests, true, Commands.TestsList);
            Assert.Empty(catalog);
            await Assert.ThrowsAsync<ServerReplyException>(() =>
                client.RequestAsync<TestContent>(Commands.GetTest, TestName, Commands.TestData));
            Assert.Equal(original, File.ReadAllText(path));
            _server.SaveTestSettings(TestName, null, 1440, true);
            var content = await client.RequestAsync<TestContent>(Commands.GetTest, TestName, Commands.TestData);
            Assert.Equal(1440, content.TimeMinutes);
        }

        [Fact]
        public void ReservedScheduleFileIsPreservedButCannotStartARoom()
        {
            string path = Path.Combine(_server.TestsFolderPath, "Schedule.json");
            string source = File.ReadAllText(Path.Combine(_server.TestsFolderPath, TestName + ".json"));
            File.WriteAllText(path, source);
            Assert.Throws<InvalidOperationException>(() => _server.CreateRoom(new RunOptions("Schedule", "ИС", 15)));
            Assert.Equal(source, File.ReadAllText(path));
            File.WriteAllText(Path.Combine(_server.TestsFolderPath, "schedule_1.json"), source);
            _server.CreateRoom(new RunOptions("schedule_1", "ИС", 15));
            Assert.Equal(3, _server.GetRoom()!.State.Questions);
        }

        [Fact]
        public async Task EditingSourceAfterOpeningRoomDoesNotChangeQuestionsOrGrading()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            var replacement = new[] { new Question { Text = "Другой", Options = new() { "А", "Б" }, CorrectAnswerIndex = 0 } };
            File.WriteAllText(Path.Combine(_server.TestsFolderPath, TestName + ".json"),
                JsonSerializer.Serialize(replacement));
            _server.LoadAllTests();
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
