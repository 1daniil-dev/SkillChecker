using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SkillChecker.ViewModels;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public class StudentWindowTests
    {
        private readonly WpfThread _wpf;

        public StudentWindowTests(WpfThread wpf) => _wpf = wpf;

        private static IEnumerable<Button> Buttons(DependencyObject parent)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
            {
                if (child is Button button) yield return button;
                foreach (var nested in Buttons(child)) yield return nested;
            }
        }

        private Task WithWindow(Action<MainWindow, MainViewModel> test) => _wpf.RunAsync(async () =>
        {
            var dictionaries = Application.Current.Resources.MergedDictionaries;
            var original = dictionaries.ToArray();
            MainWindow? window = null;
            try
            {
                dictionaries.Clear();
                foreach (var name in new[] { "Light", "Controls" })
                {
                    var uri = new Uri("/SkillChecker;component/Desktop/" + name + ".xaml", UriKind.Relative);
                    dictionaries.Add(new ResourceDictionary { Source = uri });
                }
                window = new MainWindow();
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                test(window, Assert.IsType<MainViewModel>(window.DataContext));
            }
            finally
            {
                window?.Close();
                dictionaries.Clear();
                foreach (var dictionary in original) dictionaries.Add(dictionary);
            }
        });

        [Fact]
        public Task ThemeButtonChangesPaletteAndPreservesInput() => WithWindow((window, student) =>
        {
            student.StudentName = "Анна";
            student.StudentGroup = "ИС";
            var button = Buttons(window).First(b => AutomationProperties.GetName(b) == "Переключить тему");
            var light = Assert.IsType<SolidColorBrush>(window.Background).Color;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var dark = Assert.IsType<SolidColorBrush>(window.Background).Color;
            Assert.NotEqual(light, dark);
            Assert.NotEqual(dark, Assert.IsType<SolidColorBrush>(window.Foreground).Color);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(light, Assert.IsType<SolidColorBrush>(window.Background).Color);
            Assert.Equal("Анна", student.StudentName);
            Assert.Equal("ИС", student.StudentGroup);
            Assert.Equal(AppState.Auth, student.AppState);
        });

        [Fact]
        public Task PanelsFollowStateAndExposeAccessibleNames() => WithWindow((window, student) =>
        {
            var states = Enum.GetValues<AppState>();
            foreach (var current in states)
            {
                student.AppState = current;
                foreach (var state in states)
                {
                    var panel = Assert.IsAssignableFrom<FrameworkElement>(window.FindName(state + "Panel"));
                    Assert.Equal(state == current ? Visibility.Visible : Visibility.Collapsed, panel.Visibility);
                    Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(panel)));
                }
            }
        });

        [Fact]
        public Task RetryActionIsBoundAndHiddenWithoutPendingWork() => WithWindow((window, student) =>
        {
            student.AppState = AppState.Result;
            var panel = Assert.IsType<Grid>(window.FindName("ResultPanel"));
            var retry = Assert.Single(Buttons(panel), b => b.Command == student.RetrySubmissionCommand);
            Assert.Equal(Visibility.Collapsed, retry.Visibility);
            Assert.False(student.SubmissionPending);
        });

        [Fact]
        public Task LoginButtonsAreBoundToStudentCommands() => WithWindow((window, student) =>
        {
            var auth = Assert.IsType<Grid>(window.FindName("AuthPanel"));
            var buttons = Buttons(auth).ToList();
            var manual = Assert.Single(buttons, b => b.Command == student.ManualCommand);
            var connect = Assert.Single(buttons, b => b.Command == student.ConnectCommand);
            Assert.True(manual.IsEnabled);
            Assert.True(connect.IsDefault);
            Assert.True(connect.IsEnabled);
        });
    }
}
