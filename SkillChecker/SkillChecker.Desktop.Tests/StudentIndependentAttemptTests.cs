using SkillChecker.Data;
using SkillChecker.ViewModels;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public class StudentIndependentAttemptTests
    {
        private readonly WpfThread _wpf;
        public StudentIndependentAttemptTests(WpfThread wpf) => _wpf = wpf;

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task AbandonmentReleasesAttemptWithoutSavingResult(bool restart) => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            var student = session.Student;
            session.Server.OpenAccess(new[] { StudentSession.TestName });
            await session.StartAsync();
            student.ToggleOptionCommand.Execute(1);
            student.ReviewCommand.Execute(null);
            Assert.True(student.HasIndependentAttempt);
            Assert.Equal(1, session.Server.GetShutdownStatus()!.IndependentAttempts);
            if (restart)
                await session.RestartWithoutDiscoveryAsync();
            else
            {
                ExitDialog.Check(() => student.CancelTestCommand.Execute(null), true, "Выйти без сдачи");
                await session.UntilAsync(() => !student.Busy && student.AppState == AppState.Auth);
            }
            Assert.False(student.HasIndependentAttempt);
            Assert.Equal(!restart, student.IsConnected);
            Assert.Equal(0, session.Server.GetShutdownStatus()!.IndependentAttempts);
            using var db = new StorageContext(session.Server.DbPath);
            Assert.Empty(db.Results);
        });

        [Theory]
        [InlineData("Dark")]
        [InlineData("Light")]
        public Task OnlyConfirmedCloseEndsWork(string theme) => _wpf.RunAsync(async () =>
        {
            using var palette = ExitDialog.UseTheme(theme);
            var window = new MainWindow { Width = 800, Height = 600, ShowInTaskbar = false, Opacity = 0 };
            using var session = new StudentSession(Assert.IsType<MainViewModel>(window.DataContext));
            session.Server.OpenAccess(new[] { StudentSession.TestName });
            await session.StartAsync();
            session.Server.OpenAccess(Array.Empty<string>());
            window.Show();
            try
            {
                ExitDialog.Check(window.Close, false, "Выйти");
                Assert.True(window.IsVisible);
                Assert.Equal(1, session.Server.GetShutdownStatus()!.IndependentAttempts);
                ExitDialog.Check(window.Close, true, "Выйти");
                await session.UntilAsync(() => !window.IsVisible);
                Assert.Null(session.Server.GetShutdownStatus());
            }
            finally
            {
                session.Student.AppState = AppState.Auth;
                if (window.IsVisible) window.Close();
            }
        });

        [Fact]
        public Task NewAttemptCanBeSubmittedAfterAbandoningFirst() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            var student = session.Student;
            session.Server.OpenAccess(new[] { StudentSession.TestName });
            await session.StartAsync();
            student.ToggleOptionCommand.Execute(1);
            ExitDialog.Check(() => student.CancelTestCommand.Execute(null), true, "Выйти без сдачи");
            await session.UntilAsync(() => !student.Busy);
            session.Server.SaveTestSettings(StudentSession.TestName, null, 30, true);
            student.SelectTestCardCommand.Execute(StudentSession.TestName);
            await session.UntilAsync(() => !student.Busy && student.AppState == AppState.Testing);
            Assert.True(student.HasIndependentAttempt);
            student.SubmitCommand.Execute(null);
            await session.UntilAsync(() => !student.Busy && student.AppState == AppState.Result);
            Assert.False(student.SubmissionPending);
            Assert.False(student.HasIndependentAttempt);
            using var db = new StorageContext(session.Server.DbPath);
            Assert.Equal(0, Assert.Single(db.Results).CorrectAnswers);
        });
    }
}
