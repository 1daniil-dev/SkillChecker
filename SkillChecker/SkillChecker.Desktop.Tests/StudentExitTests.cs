using System.Runtime.CompilerServices;
using System.Windows;
using SkillChecker.Data;
using SkillChecker.ViewModels;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public class StudentExitTests
    {
        private readonly WpfThread _wpf;
        public StudentExitTests(WpfThread wpf) => _wpf = wpf;

        [Theory]
        [InlineData(AppState.Testing, "Light")]
        [InlineData(AppState.Review, "Dark")]
        public Task ClosingWindowCanBeCancelledAndConfirmed(AppState state, string theme) => _wpf.RunAsync(() =>
        {
            using var palette = ExitDialog.UseTheme(theme);
            var window = new MainWindow { Width = 800, Height = 600, ShowInTaskbar = false, Opacity = 0 };
            var student = Assert.IsType<MainViewModel>(window.DataContext);
            student.IsConnected = true; // При показе окна не запускаем поиск в сети.
            student.AppState = state;
            window.Show();
            try
            {
                ExitDialog.Check(window.Close, false, "Выйти");
                Assert.True(window.IsVisible);
                Assert.Equal(state, student.AppState);
                ExitDialog.Check(window.Close, true, "Выйти");
                Assert.False(window.IsVisible);
            }
            finally
            {
                student.AppState = AppState.Auth;
                if (window.IsVisible) window.Close();
            }
        });

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public Task StayingPreservesAnswersAndTimer(bool review, bool restart) => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            session.Server.SaveTestSettings(StudentSession.TestName, null, 15, true);
            await session.StartAsync();
            var student = session.Student;
            student.ToggleOptionCommand.Execute(1);
            student.FlagCommand.Execute(null);
            student.GoToQuestionCommand.Execute(2);
            student.CurrentTextAnswer = "Roma";
            if (review) student.ReviewCommand.Execute(null);
            var deadline = Deadline(student);

            var command = restart ? student.RestartCommand : student.CancelTestCommand;
            ExitDialog.Check(() => command.Execute(null), false, restart ? "Начать заново" : "Выйти без сдачи");
            Assert.Equal(review ? AppState.Review : AppState.Testing, student.AppState);
            Assert.Equal(3, student.QuestionNumber);
            Assert.Equal("Roma", student.CurrentTextAnswer);
            Assert.True(student.ReviewItems[0].IsFlagged);
            Assert.Equal(deadline, Deadline(student));
            student.SubmitCommand.Execute(null);
            await session.UntilAsync(() => student.AppState == AppState.Result && !student.Busy);
            Assert.True(student.ResultItems[0].IsCorrect);
            Assert.True(student.ResultItems[2].IsCorrect);
            ExitDialog.Check(() => Assert.True(student.ConfirmLeaving()), false, null);
        });

        [Fact]
        public Task ConfirmedAbandonmentReturnsToCatalogWithoutSubmission() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            await session.StartAsync();
            var student = session.Student;
            student.ToggleOptionCommand.Execute(1);
            ExitDialog.Check(() => student.CancelTestCommand.Execute(null), true, "Выйти без сдачи");
            await session.UntilAsync(() => !student.EndingAttempt && student.AppState == AppState.Auth);
            Assert.True(student.IsConnected);
            using var db = new StorageContext(session.Server.DbPath);
            Assert.Empty(db.Results);
        });

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_testEndTime")]
        private static extern ref DateTime Deadline(MainViewModel student);

        [Fact]
        public Task TimeLimitDismissesWarningAndSubmitsCurrentAnswer() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            session.Server.SaveTestSettings(StudentSession.TestName, null, 15, true);
            await session.StartAsync();
            var student = session.Student;
            student.ToggleOptionCommand.Execute(1);
            ExitDialog.Check(() => Assert.False(student.ConfirmLeaving()), null, "Выйти",
                _ => Deadline(student) = DateTime.Now.AddSeconds(-1));
            await session.UntilAsync(() => student.AppState == AppState.Result && !student.Busy);
            Assert.Contains("Время вышло", student.ResultCorrect);
            using var db = new StorageContext(session.Server.DbPath);
            Assert.Equal(1, Assert.Single(db.Results).CorrectAnswers);
        });

        [Fact]
        public Task PendingSubmissionHasItsOwnWarningAndCanStillBeRetried() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            await session.StartAsync();
            var student = session.Student;
            student.ToggleOptionCommand.Execute(1);
            session.BlockWrites(true);
            student.SubmitCommand.Execute(null);
            await session.UntilAsync(() => !student.Busy && student.SubmissionPending);
            ExitDialog.Check(() => Assert.False(student.ConfirmLeaving()), false, "Выйти",
                dialog => Assert.Equal("Сдача не подтверждена", dialog.Title));
            Assert.True(student.SubmissionPending);
            session.BlockWrites(false);
            ExitDialog.Check(() => Assert.False(student.ConfirmLeaving()), null, "Выйти",
                _ => student.RetrySubmissionCommand.Execute(null));
            Assert.False(student.SubmissionPending);
            await session.UntilAsync(() => !student.Busy && student.ResultItems.Count > 0);
            Assert.True(student.ResultItems[0].IsCorrect);
        });
    }
}
