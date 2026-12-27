using SkillChecker.Teacher.Models;
using SkillChecker.Teacher.ViewModels;

namespace SkillChecker.Desktop.Tests
{
    public class DashboardTests
    {
        [Fact]
        public void EmptyResultsHaveNoAverageOrFilledChartSegments()
        {
            var dashboard = new Dashboard(Array.Empty<ResultRow>());
            Assert.Equal(0, dashboard.Submissions);
            Assert.Equal("—", dashboard.Average);
            Assert.All(dashboard.Bands, band =>
            {
                Assert.Equal(0, band.Count);
                Assert.Equal(0, band.Pattern[0]);
                Assert.True(double.IsFinite(band.Pattern[1]));
                Assert.True(double.IsFinite(band.Offset));
            });
        }

        [Theory]
        [InlineData(0, 3)]
        [InlineData(49.9, 3)]
        [InlineData(50, 2)]
        [InlineData(74.9, 2)]
        [InlineData(75, 1)]
        [InlineData(89.9, 1)]
        [InlineData(90, 0)]
        [InlineData(100, 0)]
        public void EachScoreFallsIntoExactlyOneBand(double score, int index)
        {
            var dashboard = new Dashboard(new[] { new ResultRow { Score = score } });
            Assert.Equal(1, dashboard.Bands.Sum(band => band.Count));
            Assert.Equal(1, dashboard.Bands[index].Count);
            Assert.True(dashboard.Bands[index].Pattern[0] > 0);
        }

        [Fact]
        public void SummaryIncludesZeroAndNumbersRowsFromMostRecent()
        {
            var start = new DateTime(2030, 10, 25, 10, 15, 0);
            var first = new ResultRow { StudentName = "Анна", Group = "ИС", Score = 0, Date = start };
            var last = new ResultRow { StudentName = "Иван", Group = "ИС", Score = 100, Date = start.AddMinutes(2) };
            var middle = new ResultRow { StudentName = "Олег", Group = "ИС", Score = 80, Date = start.AddMinutes(1) };
            var dashboard = new Dashboard(new[] { first, last, middle });

            Assert.Equal(3, dashboard.Submissions);
            Assert.Equal("ИС", dashboard.GroupLabel);
            Assert.Equal("60%", dashboard.Average);
            Assert.Equal(new[] { last, middle, first }, dashboard.Rows);
            Assert.Equal(new[] { 1, 2, 3 }, dashboard.Rows.Select(row => row.Position));
            Assert.Equal(new[] { 1, 1, 0, 1 }, dashboard.Bands.Select(b => b.Count));
        }
    }
}
