using SkillChecker.Teacher.Models;
using SkillChecker.Teacher.Views;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public sealed class ExportResultsWindowTests(WpfThread thread)
    {
        [Fact]
        public Task GroupsIgnoreCaseAndOuterSpacesButKeepDistinctNames() => thread.RunAsync(() =>
        {
            var window = new ExportResultsWindow([
                new() { Group = " ИС-31 " }, new() { Group = "ис-31" }, new() { Group = "ИС-31" },
                new() { Group = "ИС-310" }, new() { Group = "ИС31" }, new() { Group = " " }, new() { Group = "" }
            ]);
            try
            {
                Assert.Equal(new[] { "ИС-31", "ИС-310", "ИС31", "" }, window.SelectedGroups);
                Assert.Equal(new[] { 3, 1, 1, 2 }, window.Groups.Select(group => group.Count));
                Assert.Equal("(без группы) (2)", window.Groups.Last().DisplayText);
            }
            finally
            {
                window.Close();
            }
        });
    }
}
