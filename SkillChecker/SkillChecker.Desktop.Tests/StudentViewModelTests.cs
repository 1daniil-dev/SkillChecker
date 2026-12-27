using System.Windows;
using SkillChecker.ViewModels;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public class StudentViewModelTests
    {
        private readonly WpfThread _wpf;

        public StudentViewModelTests(WpfThread wpf) => _wpf = wpf;

        private Task WithStudent(Action<MainViewModel> test) => _wpf.RunAsync(() =>
        {
            var student = new MainViewModel();
            try
            {
                test(student);
            }
            finally
            {
                student.Close();
            }
        });

        [Fact]
        public Task EachStepShowsExactlyOneScreen() => WithStudent(student =>
        {
            void CheckScreen(AppState expected)
            {
                var screens = new Dictionary<AppState, Visibility>
                {
                    [AppState.Auth] = student.AuthVisibility,
                    [AppState.Wait] = student.WaitVisibility,
                    [AppState.Testing] = student.TestingVisibility,
                    [AppState.Review] = student.ReviewVisibility,
                    [AppState.Result] = student.ResultVisibility
                };
                Assert.Equal(expected, student.AppState);
                foreach (var screen in screens)
                    Assert.Equal(screen.Key == expected ? Visibility.Visible : Visibility.Collapsed, screen.Value);
            }

            CheckScreen(AppState.Auth);
            foreach (var state in new[] { AppState.Wait, AppState.Testing, AppState.Review,
                AppState.Testing, AppState.Result, AppState.Auth })
            {
                student.AppState = state;
                CheckScreen(state);
            }
        });

        [Theory]
        [InlineData("", "ИС", true, false)]
        [InlineData("Анна", " ", false, true)]
        [InlineData(" ", "", true, true)]
        public Task MissingFieldsAreHighlightedUntilEdited(string name, string group, bool nameError, bool groupError) =>
            WithStudent(student =>
            {
                student.StudentName = name;
                student.StudentGroup = group;
                student.ConnectCommand.Execute(null);

                Assert.Equal(nameError, student.IsNameError);
                Assert.Equal(groupError, student.IsGroupError);
                Assert.False(student.Busy);
                Assert.False(student.IsConnected);
                student.StudentName = "Анна";
                Assert.False(student.IsNameError);
                Assert.Equal(groupError, student.IsGroupError);
                student.StudentGroup = "ИС";
                Assert.False(student.IsGroupError);
            });

        [Theory]
        [InlineData("", "9000", "IP")]
        [InlineData("127.0.1", "9000", "IP")]
        [InlineData("256.0.0.1", "9000", "IP")]
        [InlineData("127.0.0.1", "0", "порт")]
        [InlineData("127.0.0.1", "65536", "порт")]
        [InlineData("127.0.0.1", "abc", "порт")]
        public Task ManualEntryRejectsInvalidAddressBeforeConnecting(string ip, string port, string hint) =>
            WithStudent(student =>
            {
                student.ManualCommand.Execute(null);
                Assert.Equal(Visibility.Visible, student.ManualVisibility);
                Assert.Equal(Visibility.Collapsed, student.ListVisibility);
                student.StudentName = "Анна";
                student.StudentGroup = "ИС";
                student.ServerIp = ip;
                student.ServerPort = port;
                student.ConnectCommand.Execute(null);

                Assert.Contains(hint, student.StatusMessage);
                Assert.False(student.IsConnected);
                Assert.False(student.Busy);
                Assert.Equal(AppState.Auth, student.AppState);
            });

        [Theory]
        [InlineData("")]
        [InlineData("12345")]
        [InlineData("1234567")]
        [InlineData("12 А456")]
        [InlineData("１２３４５６")]
        public Task CodeRequiresSixAsciiDigits(string code) => WithStudent(student =>
        {
            student.ManualCommand.Execute(null);
            student.StudentName = "Анна";
            student.StudentGroup = "ИС";
            student.LessonCode = code;
            student.ConnectCommand.Execute(null);

            Assert.Contains("шесть цифр", student.StatusMessage);
            Assert.False(student.Busy);
            Assert.False(student.IsConnected);
        });

        [Fact]
        public Task ChangingEntryModeClearsPreviousLessonCode() => WithStudent(student =>
        {
            Assert.True(student.CodeEnabled);
            student.LessonCode = "123456";
            student.WithoutCode = true;
            Assert.False(student.CodeEnabled);
            Assert.Empty(student.LessonCode);
            student.WithoutCode = false;
            Assert.True(student.CodeEnabled);
            Assert.Empty(student.LessonCode);
        });
    }
}
