using SkillChecker.Common.Protocol;
using SkillCheckerServer;

namespace SkillChecker.Tests
{
    public class SessionTimingTests
    {
        private readonly DateTimeOffset _now = new DateTimeOffset(2030, 10, 25, 10, 0, 0, TimeSpan.Zero);
        private readonly Guid _student = Guid.NewGuid();

        [Theory]
        [InlineData(1)]
        [InlineData(1440)]
        public void ScheduledStartAndLastSecondRespectDuration(int minutes)
        {
            var start = _now.AddMinutes(2);
            var run = new TestingSession(new RunOptions("Тест", "ИС", minutes, start), _now);
            Assert.True(run.Join(_student, _now));
            run.Advance(start.AddTicks(-1));
            Assert.Equal(RunStage.Waiting, run.Stage);
            run.Advance(start);
            Assert.Equal(start, run.StartedAt);
            Assert.Equal(minutes * 60, run.Remaining(_student, start));

            var end = start.AddMinutes(minutes);
            Assert.Equal(1, run.Remaining(_student, end.AddMilliseconds(-1)));
            run.Advance(end);
            Assert.Equal(RunStage.Finished, run.Stage);
            Assert.Equal(0, run.Remaining(_student, end));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(0)]
        [InlineData(1441)]
        public void RejectsInvalidSessionDuration(int minutes)
        {
            var options = new RunOptions("Тест", "ИС", minutes);
            Assert.Throws<ArgumentException>(() => new TestingSession(options, _now));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(0)]
        public void InvalidRescheduleKeepsOriginalStart(int offset)
        {
            var start = _now.AddHours(1);
            var run = new TestingSession(new RunOptions("Тест", "ИС", 15, start), _now);
            Assert.Throws<InvalidOperationException>(() => run.Schedule(_now.AddSeconds(offset), _now));
            Assert.Equal(start, run.Options.StartAt);
            Assert.Equal(RunStage.Waiting, run.Stage);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(61)]
        public void InvalidExtensionDoesNotChangeRemainingTime(int minutes)
        {
            var run = new TestingSession(new RunOptions("Тест", "ИС", 15), _now);
            run.Join(_student, _now);
            run.Start(_now);
            Assert.Throws<InvalidOperationException>(() => run.Extend(minutes, _now));
            Assert.Equal(900, run.Remaining(_student, _now));
            Assert.Equal(15, run.Options.Minutes);
        }

        [Fact]
        public void ExtensionBeforeDeadlineAlsoExtendsAdmission()
        {
            var run = new TestingSession(new RunOptions("Тест", "ИС", 15), _now);
            run.Join(_student, _now);
            run.Start(_now);
            var end = _now.AddMinutes(15);
            run.Extend(60, end.AddSeconds(-1));
            var late = Guid.NewGuid();
            Assert.True(run.Join(late, end));
            Assert.Equal(3600, run.Remaining(late, end));
            Assert.Equal(3600, run.Remaining(_student, end));
            Assert.False(run.Join(Guid.NewGuid(), end.AddHours(1)));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void DeliveryWindowIncludesExactlyTenSeconds(bool stoppedByTeacher)
        {
            var run = new TestingSession(new RunOptions("Тест", "ИС", 15), _now);
            Assert.True(run.Join(_student, _now));
            run.Start(_now);
            var end = _now.AddMinutes(stoppedByTeacher ? 5 : 15);
            if (stoppedByTeacher) run.Finish(end);
            else run.Advance(end);

            Assert.Equal(RunStage.Finished, run.Stage);
            Assert.Equal(stoppedByTeacher, run.StoppedEarly);
            Assert.Equal(0, run.Remaining(_student, end));
            Assert.True(run.CanSubmit(_student, end.AddSeconds(10)));
            Assert.False(run.CanSubmit(_student, end.AddSeconds(10).AddTicks(1)));
        }

        [Fact]
        public void CancelledScheduleWaitsForManualStartAndKeepsFullDuration()
        {
            var run = new TestingSession(new RunOptions("Тест", "ИС", 15, _now.AddMinutes(2)), _now);
            Assert.True(run.Join(_student, _now));
            run.Schedule(null, _now.AddMinutes(1));
            var later = _now.AddMinutes(5);
            run.Advance(later);

            Assert.Equal(RunStage.Waiting, run.Stage);
            Assert.Null(run.StartedAt);
            Assert.Null(run.Remaining(_student, later));
            run.Start(later);
            Assert.Equal(later, run.StartedAt);
            Assert.Equal(900, run.Remaining(_student, later));
        }

        [Fact]
        public void IndividualTimerKeepsRoomOpenButNotAdmissionAtGroupDeadline()
        {
            var run = new TestingSession(new RunOptions("Тест", "ИС", 15, Individual: true), _now);
            run.Join(_student, _now);
            run.Start(_now);
            var end = _now.AddMinutes(15);
            var late = Guid.NewGuid();
            Assert.True(run.Join(late, end.AddSeconds(-1)));
            Assert.False(run.Join(Guid.NewGuid(), end));
            Assert.Equal(RunStage.Running, run.Stage);
            Assert.Equal(0, run.Remaining(_student, end));
            Assert.Equal(899, run.Remaining(late, end));
            Assert.Equal(899, run.Remaining(Guid.Empty, end));
            Assert.False(run.CanReview);
            run.Advance(end.AddSeconds(899));
            Assert.True(run.CanReview);
            Assert.False(run.StoppedEarly);
        }

        [Fact]
        public void RejectedExtensionLeavesBothDeadlinesUnchanged()
        {
            var run = new TestingSession(new RunOptions("Тест", "ИС", 1435), _now);
            run.Join(_student, _now);
            run.Start(_now);
            var now = _now.AddMinutes(1);
            run.Extend(5, now);
            Assert.Throws<InvalidOperationException>(() => run.Extend(1, now));
            Assert.Equal(1440, run.Options.Minutes);
            Assert.Equal(1439 * 60, run.Remaining(_student, now));
            Assert.False(run.Join(Guid.NewGuid(), _now.AddDays(1)));
        }
    }
}
