using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using System.Windows;
using SkillChecker.Data;
using SkillChecker.ViewModels;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public class StudentRecoveryTests
    {
        private readonly WpfThread _wpf;

        public StudentRecoveryTests(WpfThread wpf) => _wpf = wpf;

        [Fact]
        public Task IndependentWorkSurvivesCodeChangeAfterAccessCloses() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            session.Server.OpenAccess(new[] { StudentSession.TestName });
            session.Server.SaveTestSettings(StudentSession.TestName, null, 15, true);
            await session.StartAsync();
            var student = session.Student;
            student.ToggleOptionCommand.Execute(1);
            student.FlagCommand.Execute(null);
            student.NextQuestionCommand.Execute(null);
            student.ToggleOptionCommand.Execute(0);
            student.ToggleOptionCommand.Execute(2);
            student.NextQuestionCommand.Execute(null);
            student.CurrentTextAnswer = "Рим";

            session.Server.OpenAccess(Array.Empty<string>());
            session.RotateLessonCode();
            bool lost = false;
            student.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(student.ConnectionNotice) && student.ConnectionNotice.Length > 0)
                    lost = true;
            };
            session.BreakConnection();
            await session.UntilAsync(() => lost && student.ConnectionNotice.Length == 0);

            Assert.Equal(AppState.Testing, student.AppState);
            Assert.Equal(3, student.QuestionNumber);
            Assert.Equal("Рим", student.CurrentTextAnswer);
            Assert.True(student.ReviewItems[0].IsFlagged);
            Assert.Equal(Visibility.Visible, student.TimerVisibility);
            student.ReviewCommand.Execute(null);
            Assert.All(student.ReviewItems, item => Assert.True(item.IsAnswered));
            student.SubmitCommand.Execute(null);
            await session.UntilAsync(() => student.AppState == AppState.Result && !student.Busy);
            Assert.False(student.SubmissionPending);
            Assert.Equal("100%", student.ResultScore);
            Assert.True(Assert.Single(session.Server.Monitor.Snapshot()).Completed);
            using var db = new StorageContext(session.Server.DbPath);
            var work = Assert.Single(db.Results);
            Assert.Null(work.RunId);
            Assert.Equal(3, work.CorrectAnswers);
        });

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task TemporaryOutageBeforeSubmissionRecoversOriginalAnswers(bool manual) => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            session.Server.Lesson.SetRequired(false);
            await session.StartAsync();
            var student = session.Student;
            student.ToggleOptionCommand.Execute(1);
            student.ReviewCommand.Execute(null);
            session.Server.Stop();

            student.SubmitCommand.Execute(null);
            await session.UntilAsync(() => student.SubmissionPending && !student.Busy);
            Assert.Equal(Visibility.Visible, student.RetryVisibility);
            using var db = new StorageContext(session.Server.DbPath);
            Assert.Empty(db.Results);

            session.ResumeListener();
            if (manual)
            {
                student.RetrySubmissionCommand.Execute(null);
                student.RetrySubmissionCommand.Execute(null);
            }
            await session.UntilAsync(() => !student.SubmissionPending && !student.Busy);
            Assert.Equal(AppState.Result, student.AppState);
            Assert.Equal(Visibility.Collapsed, student.RetryVisibility);
            Assert.StartsWith("Работа принята", student.ResultCorrect);
            Assert.True(student.ResultItems[0].IsCorrect);
            Assert.Equal(1, Assert.Single(db.Results).CorrectAnswers);
        });

        [Fact]
        public Task NewServerRejectsUnsavedAttemptFromPreviousProcess() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            session.Server.Lesson.SetRequired(false);
            await session.StartAsync();
            var student = session.Student;
            var port = session.Server.Port;
            session.Server.Stop();
            session.RestartWithoutCode(port);
            student.SubmitCommand.Execute(null);
            await session.UntilAsync(() => !student.Busy && student.ResultScore == "Ошибка");
            Assert.True(student.SubmissionPending);
            Assert.Contains("Тест недоступен", student.ResultCorrect);
            using var db = new StorageContext(session.Server.DbPath);
            Assert.Empty(db.Results);
        });

        [Fact]
        public Task FailedWriteCanBeRetriedWithoutEditingOrRepeatingTheTest() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            await session.StartAsync();
            var student = session.Student;
            student.GoToQuestionCommand.Execute(2);
            student.CurrentTextAnswer = "Roma";
            student.ReviewCommand.Execute(null);
            session.BlockWrites(true);
            student.SubmitCommand.Execute(null);
            await session.UntilAsync(() => !student.Busy);
            Assert.True(student.SubmissionPending);
            Assert.Equal("Ошибка", student.ResultScore);
            Assert.Empty(student.ResultItems);

            session.BlockWrites(false);
            student.RetrySubmissionCommand.Execute(null);
            await session.UntilAsync(() => !student.Busy);
            Assert.False(student.SubmissionPending);
            Assert.Equal("Roma", student.ResultItems[2].SelectedAnswer);
            Assert.True(student.ResultItems[2].IsCorrect);
            using var db = new StorageContext(session.Server.DbPath);
            Assert.Equal(1, Assert.Single(db.Results).CorrectAnswers);
        });

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_progressTimer")]
        private static extern ref DispatcherTimer ProgressTimer(MainViewModel student);

        [Theory]
        [InlineData("Light")]
        [InlineData("Dark")]
        public Task ReviewOutageNeverResubmitsAcceptedWork(string theme) => _wpf.RunAsync(async () =>
        {
            using var palette = ExitDialog.UseTheme(theme);
            using var session = new StudentSession();
            await session.StartAsync();
            var student = session.Student;
            int notifications = 0;
            session.Server.ResultSubmitted += (_, _) => Interlocked.Increment(ref notifications);
            bool interrupted = false;
            student.PropertyChanged += (_, args) =>
            {
                if (!interrupted && args.PropertyName == nameof(student.ResultScore) && student.ResultScore.EndsWith('%'))
                {
                    interrupted = true;
                    // StudentSession пропускает форму входа, в которой запускается опрос состояния.
                    ProgressTimer(student).Start();
                    session.Server.Stop();
                }
            };
            student.ToggleOptionCommand.Execute(1);
            student.SubmitCommand.Execute(null);
            await session.UntilAsync(() => interrupted && !student.Busy);
            string score = student.ResultScore;
            Assert.EndsWith("%", score);
            Assert.False(student.SubmissionPending);
            Assert.Empty(student.ResultItems);
            Assert.Contains("Работа принята", student.ResultCorrect);
            student.RetrySubmissionCommand.Execute(null);
            session.ResumeListener();
            await session.UntilAsync(() => student.ResultItems.Count == 3);
            Assert.Equal(score, student.ResultScore);
            Assert.True(student.ResultItems[0].IsCorrect);
            Assert.Equal(1, notifications);
            using var db = new StorageContext(session.Server.DbPath);
            Assert.Single(db.Results);
        });

        [Fact]
        public Task ClosingClientCancelsScheduledRetry() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            await session.StartAsync();
            var student = session.Student;
            session.Server.Stop();
            student.SubmitCommand.Execute(null);
            await session.UntilAsync(() => !student.Busy);
            Assert.True(student.SubmissionPending);
            student.Close();
            Assert.False(student.SubmissionPending);
            student.RetrySubmissionCommand.Execute(null);
            Assert.False(student.Busy);
            using var db = new StorageContext(session.Server.DbPath);
            Assert.Empty(db.Results);
        });
    }
}
