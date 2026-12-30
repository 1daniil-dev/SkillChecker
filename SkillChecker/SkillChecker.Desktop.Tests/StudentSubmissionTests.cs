using System.Runtime.CompilerServices;
using System.Windows;
using SkillChecker.Data;
using SkillChecker.ViewModels;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public class StudentSubmissionTests
    {
        private readonly WpfThread _wpf;

        public StudentSubmissionTests(WpfThread wpf) => _wpf = wpf;

        [Fact]
        public Task DoubleSubmitStoresOneWorkAndShowsAllAnswerTypes() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            session.Server.OpenAccess(new[] { StudentSession.TestName });
            await session.StartAsync();
            var student = session.Student;
            student.ToggleOptionCommand.Execute(1);
            student.NextQuestionCommand.Execute(null);
            student.ToggleOptionCommand.Execute(2);
            student.ToggleOptionCommand.Execute(0);
            student.NextQuestionCommand.Execute(null);
            student.CurrentTextAnswer = "  Roma ";
            student.NextQuestionCommand.Execute(null);
            Assert.Equal(AppState.Review, student.AppState);
            student.SubmitCommand.Execute(null);
            student.SubmitCommand.Execute(null);
            await session.UntilAsync(() => student.AppState == AppState.Result && !student.Busy);

            Assert.True(student.IsPerfectScore);
            Assert.Equal("100%", student.ResultScore);
            Assert.Equal(5, student.ScoreLevel);
            Assert.Equal(new[] { "Б", "В, А", "Roma" }, student.ResultItems.Select(i => i.SelectedAnswer));
            Assert.Equal(new[] { "Б", "А, В", "Рим, Roma" }, student.ResultItems.Select(i => i.CorrectAnswer));
            Assert.All(student.ResultItems, item => Assert.True(item.IsCorrect));
            using var db = new StorageContext(session.Server.DbPath);
            Assert.Equal(3, Assert.Single(db.Results).CorrectAnswers);
        });

        [Fact]
        public Task SkippedAnswersStayDistinctFromIncorrectSelections() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            await session.StartAsync();
            var student = session.Student;
            student.ToggleOptionCommand.Execute(0);
            student.ReviewCommand.Execute(null);
            student.SubmitCommand.Execute(null);
            await session.UntilAsync(() => student.AppState == AppState.Result && !student.Busy);

            Assert.Equal("0%", student.ResultScore);
            Assert.False(student.IsPerfectScore);
            Assert.Equal(new[] { "А", "Пропущен", "Пропущен" }, student.ResultItems.Select(i => i.SelectedAnswer));
            Assert.All(student.ResultItems, item => Assert.False(item.IsCorrect));
            Assert.Equal(1, Assert.Single(session.Server.Monitor.Snapshot()).Progress.Answered);
        });

        // Сдвигаем только срок окончания. Сдачу инициирует обычный таймер WPF.
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_testEndTime")]
        private static extern ref DateTime Deadline(MainViewModel student);

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task TimerSubmitsCurrentAnswerDuringTestAndReview(bool review) => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            session.Server.SaveTestSettings(StudentSession.TestName, null, 15, true);
            await session.StartAsync();
            var student = session.Student;
            student.GoToQuestionCommand.Execute(2);
            student.CurrentTextAnswer = "Рим";
            if (review) student.ReviewCommand.Execute(null);
            Assert.Equal(review ? AppState.Review : AppState.Testing, student.AppState);
            Deadline(student) = DateTime.Now.AddSeconds(-1);
            await session.UntilAsync(() => student.AppState == AppState.Result && !student.Busy);

            Assert.Equal("00:00", student.TimerText);
            Assert.Contains("Время вышло", student.ResultCorrect);
            Assert.Contains("автоматически", student.ResultCorrect);
            Assert.True(student.ResultItems[2].IsCorrect);
            Assert.Equal("Рим", student.ResultItems[2].SelectedAnswer);
            using var db = new StorageContext(session.Server.DbPath);
            Assert.Equal(1, Assert.Single(db.Results).CorrectAnswers);
        });

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task LostConnectionDoesNotDisplayUnconfirmedGrade(bool savedBeforeDisconnect) => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            await session.StartAsync();
            var student = session.Student;
            student.ToggleOptionCommand.Execute(1);
            student.ReviewCommand.Execute(null);
            if (savedBeforeDisconnect)
                session.Server.ResultSubmitted += (_, _) => session.Server.Stop();
            else
                session.Server.Stop();

            student.SubmitCommand.Execute(null);
            await session.UntilAsync(() => student.AppState == AppState.Result && !student.Busy);
            Assert.True(student.SubmissionPending);
            Assert.Equal("Нет связи", student.ResultScore);
            Assert.Equal(Visibility.Visible, student.RetryVisibility);
            Assert.Empty(student.ResultItems);
            Assert.Contains("Сдача не подтверждена", student.ResultCorrect);
            using var db = new StorageContext(session.Server.DbPath);
            if (savedBeforeDisconnect)
                Assert.Equal(1, Assert.Single(db.Results).CorrectAnswers);
            else
                Assert.Empty(db.Results);
        });
    }
}
