using System.Windows;
using SkillChecker.ViewModels;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public class StudentNavigationTests
    {
        private readonly WpfThread _wpf;

        public StudentNavigationTests(WpfThread wpf) => _wpf = wpf;

        [Fact]
        public Task RejectedPastePreservesTheLastValidAnswer() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            await session.StartAsync();
            var student = session.Student;
            student.NextQuestionCommand.Execute(null);
            student.NextQuestionCommand.Execute(null);
            student.CurrentTextAnswer = "Рим";
            student.CurrentTextAnswer = new string('я', 8_000_000);
            Assert.Equal("Рим", student.CurrentTextAnswer);
            Assert.Contains("предыдущий ответ", student.AnswerWarning);
            student.PrevQuestionCommand.Execute(null);
            Assert.Empty(student.AnswerWarning);
            student.NextQuestionCommand.Execute(null);
            Assert.Equal("Рим", student.CurrentTextAnswer);
            student.CurrentTextAnswer = new string('я', 7_500_000);
            Assert.Contains("осталось", student.AnswerWarning);
            student.CurrentTextAnswer = "Roma";
            Assert.Empty(student.AnswerWarning);
        });

        [Fact]
        public Task BackAndNextRestoreSelectionsAndFlags() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            await session.StartAsync();
            var student = session.Student;
            Assert.Equal(3, student.TotalQuestions);
            Assert.Equal(1, student.QuestionNumber);
            Assert.False(student.PrevQuestionCommand.CanExecute(null));
            Assert.Equal(Visibility.Collapsed, student.TimerVisibility);

            student.ToggleOptionCommand.Execute(0);
            student.ToggleOptionCommand.Execute(1);
            student.FlagCommand.Execute(null);
            student.NextQuestionCommand.Execute(null);
            Assert.True(student.IsCurrentMultiple);
            Assert.True(student.PrevQuestionCommand.CanExecute(null));
            student.ToggleOptionCommand.Execute(0);
            student.ToggleOptionCommand.Execute(1);
            student.ToggleOptionCommand.Execute(2);
            student.ToggleOptionCommand.Execute(1);
            student.PrevQuestionCommand.Execute(null);

            Assert.Equal(1, student.SelectedOptionIndex);
            Assert.Equal(1, Assert.Single(student.CurrentOptions, o => o.IsSelected).Index);
            Assert.True(student.ReviewItems[0].IsFlagged);
            student.FlagCommand.Execute(null);
            student.NextQuestionCommand.Execute(null);
            Assert.Equal(new[] { 0, 2 }, student.CurrentMultipleSelected);
            Assert.Equal(new[] { true, false, true }, student.CurrentOptions.Select(o => o.IsSelected));
            Assert.False(student.ReviewItems[0].IsFlagged);
            Assert.True(student.ReviewItems[1].IsCurrent);
        });

        [Fact]
        public Task ReviewTracksSkippedQuestionsAndEditsAfterReturning() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            await session.StartAsync();
            var student = session.Student;
            student.NextQuestionCommand.Execute(null);
            student.FlagCommand.Execute(null);
            student.NextQuestionCommand.Execute(null);
            Assert.True(student.IsCurrentText);
            student.CurrentTextAnswer = "   ";
            student.NextQuestionCommand.Execute(null);
            Assert.Equal(AppState.Review, student.AppState);
            Assert.All(student.ReviewItems, item => Assert.False(item.IsAnswered));
            Assert.True(student.ReviewItems[1].IsFlagged);

            student.GoToQuestionCommand.Execute(2);
            Assert.Equal(AppState.Testing, student.AppState);
            student.CurrentTextAnswer = "  Рим ";
            student.ReviewCommand.Execute(null);
            Assert.True(student.ReviewItems[2].IsAnswered);
            student.GoToQuestionCommand.Execute(0);
            student.ToggleOptionCommand.Execute(1);
            student.GoToQuestionCommand.Execute(2);
            Assert.Equal("Рим", student.CurrentTextAnswer);
            Assert.Equal(new[] { true, false, true }, student.ReviewItems.Select(item => item.IsAnswered));
        });

        [Fact]
        public Task InvalidNavigationAndOptionIndicesKeepCurrentAnswer() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            await session.StartAsync();
            var student = session.Student;
            student.ToggleOptionCommand.Execute(1);
            foreach (var value in new[] { "-1", "3", "abc" })
            {
                student.GoToQuestionCommand.Execute(value);
                student.ToggleOptionCommand.Execute(value);
            }
            Assert.Equal(1, student.QuestionNumber);
            Assert.Equal(1, student.SelectedOptionIndex);
            student.GoToQuestionCommand.Execute(2);
            student.CurrentTextAnswer = "Roma";
            student.ToggleOptionCommand.Execute(0);
            Assert.Equal(-1, student.SelectedOptionIndex);
            Assert.Equal("Roma", student.CurrentTextAnswer);
        });

        [Fact]
        public Task WaitingStudentReturnsToCatalogWhenTeacherHidesTest() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            session.Server.SaveTestSettings(StudentSession.TestName, DateTime.Now.AddHours(1), 15, true);
            await session.ConnectAsync();
            var student = session.Student;
            var card = Assert.Single(student.TestCards);
            Assert.True(card.IsScheduled);
            student.SelectTestCardCommand.Execute(card.Name);
            Assert.Equal(AppState.Wait, student.AppState);
            Assert.False(student.CanStartFromWait);
            Assert.Equal(card.Name, student.WaitTestName);

            session.Server.SaveTestSettings(card.Name, null, 15, false);
            await session.UntilAsync(() => student.AppState == AppState.Auth && !student.Busy);
            Assert.Empty(student.TestCards);
            Assert.Contains("закрыл доступ", student.StatusMessage);
        });
    }
}
