using System.Runtime.CompilerServices;
using System.Windows;
using SkillChecker.Data;
using SkillChecker.ViewModels;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public class StudentRestartTests
    {
        private readonly WpfThread _wpf;

        public StudentRestartTests(WpfThread wpf) => _wpf = wpf;

        // Имитируем уже запущенный поиск, чтобы перезапуск не отправлял UDP в локальную сеть.
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_search")]
        private static extern ref CancellationTokenSource? Search(MainViewModel student);

        private static void Restart(MainViewModel student)
        {
            using var search = new CancellationTokenSource();
            Search(student) = search;
            try
            {
                student.RestartCommand.Execute(null);
            }
            finally
            {
                Search(student) = null;
            }
        }

        [Fact]
        public Task RestartWhileWaitingReturnsToLoginWithoutSubmission() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            session.Server.SaveTestSettings(StudentSession.TestName, DateTime.Now.AddHours(1), 15, true);
            await session.ConnectAsync();
            var student = session.Student;
            student.SelectTestCardCommand.Execute(StudentSession.TestName);
            Assert.Equal(AppState.Wait, student.AppState);
            Assert.False(student.StartFromWaitCommand.CanExecute(null));
            Restart(student);
            Assert.Equal(AppState.Auth, student.AppState);
            Assert.False(student.IsConnected);
            Assert.Empty(student.SelectedTestName);
            using var db = new AppDbContext(session.Server.DbPath);
            Assert.Empty(db.Results);
        });

        [Fact]
        public Task RestartClearsTimerFlagsAndAnswersBeforeSecondAttempt() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            session.Server.SaveTestSettings(StudentSession.TestName, null, 10, true);
            await session.StartAsync();
            var student = session.Student;
            Assert.Equal(Visibility.Visible, student.TimerVisibility);
            student.ToggleOptionCommand.Execute(1);
            student.FlagCommand.Execute(null);
            student.NextQuestionCommand.Execute(null);
            student.ToggleOptionCommand.Execute(0);
            student.GoToQuestionCommand.Execute(2);
            student.CurrentTextAnswer = "Рим";
            student.ReviewCommand.Execute(null);
            student.SubmitCommand.Execute(null);
            await session.UntilAsync(() => student.AppState == AppState.Result && !student.Busy);
            Assert.True(student.ResultItems[2].IsCorrect);

            Restart(student);
            Assert.Equal(AppState.Auth, student.AppState);
            Assert.False(student.IsConnected);
            Assert.Empty(student.SelectedTestName);
            Assert.Empty(student.TimerText);
            Assert.Equal(Visibility.Collapsed, student.TimerVisibility);

            session.Server.SaveTestSettings(StudentSession.TestName, null, 0, true);
            await session.StartAsync();
            Assert.Equal(1, student.QuestionNumber);
            Assert.Equal(-1, student.SelectedOptionIndex);
            Assert.Equal(Visibility.Collapsed, student.TimerVisibility);
            Assert.All(student.ReviewItems, item =>
            {
                Assert.False(item.IsAnswered);
                Assert.False(item.IsFlagged);
            });
            student.NextQuestionCommand.Execute(null);
            Assert.Empty(student.CurrentMultipleSelected);
            student.NextQuestionCommand.Execute(null);
            Assert.Empty(student.CurrentTextAnswer);
            student.NextQuestionCommand.Execute(null);
            student.SubmitCommand.Execute(null);
            await session.UntilAsync(() => student.AppState == AppState.Result && !student.Busy);
            Assert.Equal("0%", student.ResultScore);
            Assert.All(student.ResultItems, item => Assert.Equal("Пропущен", item.SelectedAnswer));
            using var db = new AppDbContext(session.Server.DbPath);
            Assert.Equal(new[] { 0, 2 }, db.Results.OrderBy(r => r.CorrectAnswers).Select(r => r.CorrectAnswers).ToArray());
        });
    }
}
