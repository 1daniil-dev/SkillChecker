using SkillChecker.Common.Protocol;
using SkillChecker.Teacher.ViewModels;
using SkillCheckerServer;

namespace SkillChecker.Desktop.Tests
{
    public class MonitorViewModelTests
    {
        private readonly StudentProgress _progress = new StudentProgress(
            Guid.NewGuid(), "Анна", "ИС", StudentStage.Testing, "Сети", 12, 20, 125);

        [Theory]
        [InlineData(125, "02:05")]
        [InlineData(0, "00:00")]
        [InlineData(3600, "60:00")]
        [InlineData(null, "—")]
        public void RowShowsAnsweredFractionAndRemainingTime(int? seconds, string expected)
        {
            var progress = _progress with { SecondsLeft = seconds };
            var row = new MonitorRow(new LiveStudent(progress, true, false));
            Assert.Equal("12/20", row.Fraction);
            Assert.Equal(0.6, row.Ratio);
            Assert.Equal(expected, row.Time);
        }

        [Fact]
        public void ChoosingStudentHasNoTestTimeOrProgress()
        {
            var progress = new StudentProgress(Guid.NewGuid(), "Иван", "ИС");
            var row = new MonitorRow(new LiveStudent(progress, true, false));
            Assert.Equal("Выбирает тест", row.Status);
            Assert.Equal("—", row.Test);
            Assert.Equal("—", row.Fraction);
            Assert.Equal(0, row.Ratio);
            Assert.Equal("—", row.Time);
        }

        [Fact]
        public void ReconnectionUpdatesExistingRowAndCompletionTakesPriority()
        {
            var monitor = new MonitorViewModel();
            var active = new LiveStudent(_progress, true, false);
            monitor.Update(new() { active });
            var row = Assert.Single(monitor.Rows);
            Assert.Equal("Проходит", row.Status);
            Assert.Equal(1, monitor.Active);

            monitor.Update(new() { active with { Connected = false } });
            Assert.Same(row, Assert.Single(monitor.Rows));
            Assert.Equal("Нет связи", row.Status);
            Assert.Equal(1, monitor.Offline);
            Assert.Equal(0, monitor.Active);
            Assert.Equal(0, monitor.Online);

            var review = active with { Progress = _progress with { Stage = StudentStage.Reviewing, Answered = 15 } };
            monitor.Update(new() { review });
            Assert.Equal("Проверяет", row.Status);
            Assert.Equal("15/20", row.Fraction);
            Assert.Equal(1, monitor.Active);
            Assert.Equal(1, monitor.Online);
            monitor.Update(new() { review with { Completed = true, Connected = false } });
            Assert.Equal("Завершил", row.Status);
            Assert.Equal(1, monitor.Finished);
            Assert.Equal(0, monitor.Offline);
            Assert.Equal(0, monitor.Active);
        }

        [Fact]
        public void CombinedFiltersAndResetKeepAllOriginalStudents()
        {
            var monitor = new MonitorViewModel();
            var otherGroup = _progress with { SessionId = Guid.NewGuid(), Group = "ИТ" };
            var otherTest = _progress with { SessionId = Guid.NewGuid(), TestName = "История" };
            monitor.Update(new()
            {
                new LiveStudent(_progress, true, false),
                new LiveStudent(otherGroup, false, false),
                new LiveStudent(otherTest, false, true)
            });
            monitor.Group = "ИС";
            monitor.Test = "Сети";
            Assert.Equal(_progress.SessionId, Assert.Single(monitor.Rows).Progress.SessionId);
            Assert.Equal(0, monitor.Offline);
            Assert.Equal(0, monitor.Finished);
            monitor.Status = "Завершил";
            Assert.Empty(monitor.Rows);
            Assert.Contains("фильтрам", monitor.EmptyText);

            monitor.Reset.Execute(null);
            Assert.Equal(3, monitor.Rows.Count);
            Assert.Equal(1, monitor.Online);
            Assert.Equal(1, monitor.Offline);
            Assert.Equal(1, monitor.Finished);
            monitor.Update(new());
            Assert.Empty(monitor.Rows);
            Assert.Equal(0, monitor.Finished);
            Assert.Contains("после входа", monitor.EmptyText);
        }
    }
}
