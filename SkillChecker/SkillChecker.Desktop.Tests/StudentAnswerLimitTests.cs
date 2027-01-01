using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using SkillChecker.ViewModels;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public class StudentAnswerLimitTests(WpfThread wpf)
    {
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_textCapacity")]
        private static extern ref int Capacity(MainViewModel student);

        private static IEnumerable<FrameworkElement> Children(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is FrameworkElement element) yield return element;
                foreach (var nested in Children(child)) yield return nested;
            }
        }

        [Theory]
        [InlineData("Dark")]
        [InlineData("Light")]
        public Task FieldRestoresWholeAnswerAfterOversizedInsert(string theme) => wpf.RunAsync(async () =>
        {
            using var palette = ExitDialog.UseTheme(theme);
            var window = new MainWindow { Width = 800, Height = 600, ShowInTaskbar = false, Opacity = 0 };
            var student = Assert.IsType<MainViewModel>(window.DataContext);
            using var session = new StudentSession(student);
            await session.StartAsync();
            student.GoToQuestionCommand.Execute(2);
            window.Show();
            try
            {
                window.UpdateLayout();
                var field = Assert.Single(Children(window).OfType<TextBox>(),
                    box => box.IsVisible && AutomationProperties.GetName(box) == "Ваш ответ");
                Capacity(student) = 6;
                field.SelectedText = "Рим";
                Assert.Equal("Рим", student.CurrentTextAnswer);
                field.SelectAll();
                field.SelectedText = "Рим!";
                await session.UntilAsync(() => field.Text == "Рим");
                Assert.Contains("предыдущий ответ", student.AnswerWarning);
                window.UpdateLayout();
                var notice = Assert.Single(Children(window).OfType<TextBlock>(),
                    block => block.IsVisible && block.Text == student.AnswerWarning);
                Assert.InRange(notice.ActualWidth, 1, window.ActualWidth);
                student.SubmitCommand.Execute(null);
                await session.UntilAsync(() => !student.Busy);
                Assert.True(student.ResultItems[2].IsCorrect);
            }
            finally
            {
                student.AppState = AppState.Auth;
                window.Close();
            }
        });
    }
}
