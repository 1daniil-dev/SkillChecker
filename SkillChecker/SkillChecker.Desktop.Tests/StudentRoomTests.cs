using System.Runtime.CompilerServices;
using System.Windows;
using SkillChecker.Common.Protocol;
using SkillChecker.Data;
using SkillChecker.ViewModels;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public class StudentRoomTests
    {
        private readonly WpfThread _wpf;

        public StudentRoomTests(WpfThread wpf) => _wpf = wpf;

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "SyncRoom")]
        private static extern void SyncRoom(MainViewModel student);

        private static async Task JoinAsync(StudentSession session, RunOptions options)
        {
            session.Server.CreateRoom(options);
            await session.ConnectAsync();
            var student = session.Student;
            Assert.Empty(student.TestCards);
            SyncRoom(student);
            await session.UntilAsync(() => student.AppState == AppState.Wait);
            Assert.Equal(options.Test, student.WaitTestName);
            Assert.False(student.CanStartFromWait);
            Assert.Equal(Visibility.Collapsed, student.LegacyStart);
        }

        private static async Task StartAsync(StudentSession session)
        {
            session.Server.UpdateRoom((run, now) => run.Start(now));
            await session.UntilAsync(() => session.Student.AppState == AppState.Testing && !session.Student.Busy);
            Assert.Equal(Visibility.Visible, session.Student.TimerVisibility);
            Assert.Equal(3, session.Student.TotalQuestions);
        }

        [Fact]
        public Task AbandoningGroupWorkAsksOnlyOnce() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            await JoinAsync(session, new RunOptions(StudentSession.TestName, "ИС", 15));
            await StartAsync(session);
            var student = session.Student;
            session.WithoutDiscovery(() =>
                ExitDialog.Check(() => student.CancelTestCommand.Execute(null), true, "Выйти без сдачи"));
            Assert.Equal(AppState.Auth, student.AppState);
            Assert.False(student.IsConnected);
            using var db = new StorageContext(session.Server.DbPath);
            Assert.Empty(db.Results);
        });

        [Fact]
        public Task ChangingScheduleUpdatesWaitingCardAndManualStartOpensFirstQuestion() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            var student = session.Student;
            await JoinAsync(session, new RunOptions(StudentSession.TestName, "ИС", 15));
            Assert.Equal(Visibility.Visible, student.ManualWait);
            Assert.Equal(Visibility.Collapsed, student.ScheduledWait);
            Assert.Empty(student.WaitDate);

            var start = DateTimeOffset.Now.AddHours(2);
            session.Server.UpdateRoom((run, now) => run.Schedule(start, now));
            await session.UntilAsync(() => student.ScheduledWait == Visibility.Visible);
            Assert.Equal(start.LocalDateTime.ToString("dd.MM.yyyy в HH:mm"), student.WaitDate);
            Assert.Equal(Visibility.Collapsed, student.ManualWait);

            session.Server.UpdateRoom((run, now) => run.Schedule(null, now));
            await session.UntilAsync(() => student.ManualWait == Visibility.Visible);
            Assert.Empty(student.WaitDate);
            await StartAsync(session);
            Assert.Equal(1, student.QuestionNumber);
            Assert.Equal("Один", student.QuestionText);
        });

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task SeparateReviewKeepsConfirmedScore(bool immediate) => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            session.Server.SeparateReview = true;
            var student = session.Student;
            student.SeparateReview = true;
            await JoinAsync(session, new RunOptions(StudentSession.TestName, "ИС", 15, ImmediateReview: immediate));
            await StartAsync(session);
            student.ToggleOptionCommand.Execute(1);
            student.ReviewCommand.Execute(null);
            student.SubmitCommand.Execute(null);
            await session.UntilAsync(() => student.AppState == AppState.Result && !student.Busy);
            Assert.False(student.SubmissionPending);
            Assert.EndsWith("%", student.ResultScore);
            var score = student.ResultScore;
            if (!immediate)
            {
                Assert.Empty(student.ResultItems);
                session.Server.UpdateRoom((room, now) => room.Finish(now));
            }
            await session.UntilAsync(() => student.ResultItems.Count == 3);
            Assert.Equal(score, student.ResultScore);
            using var db = new StorageContext(session.Server.DbPath);
            Assert.Single(db.Results);
        });

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task TeacherFinishSubmitsExactlyOnceAndKeepsCurrentAnswer(bool review) => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            await JoinAsync(session, new RunOptions(StudentSession.TestName, "ИС", 15));
            await StartAsync(session);
            var student = session.Student;
            student.ToggleOptionCommand.Execute(1);
            if (review) student.ReviewCommand.Execute(null);

            session.Server.UpdateRoom((run, now) => run.Finish(now));
            await session.UntilAsync(() => student.AppState == AppState.Result && !student.Busy);
            Assert.Contains("Преподаватель завершил", student.ResultCorrect);
            Assert.Contains("автоматически", student.ResultCorrect);
            Assert.True(student.ResultItems[0].IsCorrect);
            Assert.Equal(1, student.ScoreLevel);
            using var db = new StorageContext(session.Server.DbPath);
            var result = Assert.Single(db.Results);
            Assert.Equal(session.Server.GetRoom()!.State.Id, result.RunId);
            Assert.Equal(1, result.CorrectAnswers);
        });

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task ReviewAppearsOnlyWhenTeacherAllowsIt(bool immediate) => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            await JoinAsync(session, new RunOptions(StudentSession.TestName, "ИС", 15, ImmediateReview: immediate));
            await StartAsync(session);
            var student = session.Student;
            student.ToggleOptionCommand.Execute(1);
            student.ReviewCommand.Execute(null);
            student.SubmitCommand.Execute(null);
            await session.UntilAsync(() => student.AppState == AppState.Result && !student.Busy);
            Assert.Equal(immediate ? 3 : 0, student.ResultItems.Count);
            var score = student.ResultScore;
            if (!immediate)
            {
                Assert.Contains("после завершения", student.ResultCorrect);
                session.Server.UpdateRoom((run, now) => run.Finish(now));
                await session.UntilAsync(() => student.ResultItems.Count == 3);
            }
            Assert.Equal(score, student.ResultScore);
            Assert.Equal("Б", student.ResultItems[0].CorrectAnswer);
            Assert.Equal("Пропущен", student.ResultItems[1].SelectedAnswer);
            Assert.Equal("Рим, Roma", student.ResultItems[2].CorrectAnswer);
            using var db = new StorageContext(session.Server.DbPath);
            Assert.Single(db.Results);
        });

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task LostReplyIsConfirmedAutomaticallyWithoutEarlyReview(bool changeCode) => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            await JoinAsync(session, new RunOptions(StudentSession.TestName, "ИС", 15));
            await StartAsync(session);
            var student = session.Student;
            student.ToggleOptionCommand.Execute(1);
            student.ReviewCommand.Execute(null);
            int notifications = 0;
            session.Server.ResultSubmitted += (_, _) =>
            {
                if (Interlocked.Increment(ref notifications) != 1) return;
                if (changeCode) session.RotateLessonCode();
                session.BreakConnection();
            };
            student.SubmitCommand.Execute(null);
            await session.UntilAsync(() => student.SubmissionPending && !student.Busy);
            Assert.Empty(student.ResultItems);
            Assert.Equal(Visibility.Visible, student.RetryVisibility);
            await session.UntilAsync(() => !student.SubmissionPending && !student.Busy);
            Assert.Contains("после завершения", student.ResultCorrect);
            Assert.Empty(student.ResultItems);
            Assert.Equal(Visibility.Collapsed, student.RetryVisibility);

            session.Server.UpdateRoom((run, now) => run.Finish(now));
            await session.UntilAsync(() => student.ResultItems.Count == 3);
            Assert.True(student.ResultItems[0].IsCorrect);
            Assert.Equal(1, notifications);
            Assert.True(Assert.Single(session.Server.Monitor.Snapshot()).Completed);
            var participant = Assert.Single(session.Server.GetRoom()!.Members);
            using var db = new StorageContext(session.Server.DbPath);
            var work = Assert.Single(db.Results);
            Assert.Equal(participant.Id, work.ParticipantId);
            Assert.Equal(1, work.CorrectAnswers);
        });
    }
}
