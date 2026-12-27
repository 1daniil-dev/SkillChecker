using System.Windows;
using System.Windows.Controls;
using SkillChecker.Teacher.Models;
using SkillChecker.Teacher.Views;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public class AccessViewTests
    {
        private readonly WpfThread _wpf;
        private readonly TestInfo[] _tests =
        {
            new TestInfo { Name = "Сети", QuestionCount = 5 },
            new TestInfo { Name = "История", QuestionCount = 3, StatusLevel = 2 },
            new TestInfo { Name = "Пустой" }
        };

        public AccessViewTests(WpfThread wpf) => _wpf = wpf;

        [Fact]
        public Task NewAccessSkipsEmptyAndInitiallyHiddenTests() => _wpf.RunAsync(() =>
        {
            var view = new AccessView(_tests, new());
            Assert.Equal("Сети", Assert.Single(view.Selected));
            Assert.Equal(2, ((ItemsControl)view.FindName("Choices")).Items.Count);
            Assert.Null(((CheckBox)view.FindName("All")).IsChecked);
            Assert.True(((Button)view.FindName("Save")).IsEnabled);
        });

        [Fact]
        public Task SelectingFilteredItemsPreservesChoicesOutsideSearch() => _wpf.RunAsync(() =>
        {
            var view = new AccessView(_tests, new() { "История" });
            Assert.Equal("История", Assert.Single(view.Selected));
            var search = (TextBox)view.FindName("Search");
            var all = (CheckBox)view.FindName("All");
            search.Text = "  СЕТ ";
            Assert.False(all.IsChecked);
            all.IsChecked = true;
            all.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Assert.Equal(new[] { "Сети", "История" }, view.Selected);

            search.Text = "история";
            all.IsChecked = false;
            all.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            search.Text = "";
            Assert.Null(all.IsChecked);
            List<string>? saved = null;
            view.Saved += names => saved = names;
            ((Button)view.FindName("Save")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("Сети", Assert.Single(saved!));
        });

        [Fact]
        public Task NoSearchMatchesKeepsSelectedTestsAndDisablesSelectAll() => _wpf.RunAsync(() =>
        {
            var view = new AccessView(_tests, new());
            ((TextBox)view.FindName("Search")).Text = "Физика";
            Assert.False(((CheckBox)view.FindName("All")).IsEnabled);
            Assert.Equal(Visibility.Visible, ((TextBlock)view.FindName("Empty")).Visibility);
            Assert.Equal("Сети", Assert.Single(view.Selected));
            Assert.True(((Button)view.FindName("Save")).IsEnabled);
        });

        [Fact]
        public Task ClearingAllDisablesSavingUntilAnotherSelection() => _wpf.RunAsync(() =>
        {
            var view = new AccessView(_tests, new() { "Сети", "История" });
            var all = (CheckBox)view.FindName("All");
            var save = (Button)view.FindName("Save");
            Assert.True(all.IsChecked);
            all.IsChecked = false;
            all.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Assert.Empty(view.Selected);
            Assert.False(save.IsEnabled);
            all.IsChecked = true;
            all.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Assert.True(save.IsEnabled);
            Assert.Equal(2, view.Selected.Count);
        });
    }
}
