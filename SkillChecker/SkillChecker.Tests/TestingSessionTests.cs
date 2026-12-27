using SkillChecker.Common.Protocol;
using SkillCheckerServer;

namespace SkillChecker.Tests
{
    public class TestingSessionTests
    {
        private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;
        private readonly Guid _student = Guid.NewGuid();

        [Fact]
        public void StartRequiresOnlineMemberEvenAfterRemovalOrLostConnection()
        {
            bool online = false;
            var run = new TestingSession(new RunOptions("Тест", "ИС", 15), _now, _ => online);
            Assert.Throws<InvalidOperationException>(() => run.Start(_now));
            run.Join(_student, _now);
            Assert.Throws<InvalidOperationException>(() => run.Start(_now));
            online = true;
            Assert.True(run.CanStart);
            run.Remove(_student);
            Assert.Throws<InvalidOperationException>(() => run.Start(_now));
        }

        [Fact]
        public void EmptyScheduledRoomWaitsForTeacherInsteadOfLockingEveryoneOut()
        {
            var run = new TestingSession(new RunOptions("Тест", "ИС", 15, _now.AddMinutes(1), false), _now);
            run.Advance(_now.AddMinutes(2));
            Assert.Equal(RunStage.Waiting, run.Stage);
            Assert.Null(run.Options.StartAt);
            Assert.True(run.Join(_student, _now.AddMinutes(3)));
            run.Start(_now.AddMinutes(4));
            Assert.Equal(900, run.Remaining(_student, _now.AddMinutes(4)));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void LateDeadlineDoesNotReopenEntryOrDelayReviewAfterSubmission(bool submitted)
        {
            var run = new TestingSession(new RunOptions("Тест", "ИС", 30, Individual: true), _now);
            run.Join(Guid.NewGuid(), _now);
            run.Start(_now);
            run.Join(_student, _now.AddMinutes(29));
            var now = _now.AddMinutes(31);
            if (submitted)
            {
                run.MarkSubmitted(_student);
                run.Advance(now);
                Assert.True(run.CanReview);
            }
            else
            {
                run.Extend(5, now);
                Assert.False(run.Join(Guid.NewGuid(), now));
                Assert.Equal(33 * 60, run.Remaining(_student, now));
            }
        }

        [Theory]
        [InlineData(true, 1800)]
        [InlineData(false, 1200)]
        public void LateStartAndReconnectRespectDeadline(bool individual, int seconds)
        {
            var run = new TestingSession(new RunOptions("Тест", "ИС", 30, Individual: individual), _now);
            Assert.True(run.Join(Guid.NewGuid(), _now));
            run.Start(_now);
            Assert.True(run.Join(_student, _now.AddMinutes(10)));
            Assert.True(run.Join(_student, _now.AddMinutes(11)));
            Assert.Equal(seconds - 60, run.Remaining(_student, _now.AddMinutes(11)));
            run.Extend(5, _now.AddMinutes(12));
            Assert.Equal(seconds + 180, run.Remaining(_student, _now.AddMinutes(12)));
            Assert.False(run.Join(Guid.NewGuid(), _now.AddMinutes(36)));
            run.Advance(_now.AddMinutes(45));
            Assert.Equal(RunStage.Finished, run.Stage);
            Assert.False(run.CanSubmit(_student, _now.AddMinutes(46)));
        }

        [Fact]
        public void EarlyFinishAcceptsOnlyPendingDeliveryAndNeverRestoresExpiredTime()
        {
            var run = new TestingSession(new RunOptions("Тест", "ИС", 15), _now);
            Assert.True(run.Join(_student, _now));
            Assert.False(run.CanSubmit(_student, _now));
            run.Start(_now);
            var end = _now.AddMinutes(2);
            run.Finish(end);
            Assert.True(run.CanSubmit(_student, end.AddSeconds(1)));
            Assert.False(run.CanSubmit(_student, end.AddSeconds(11)));
            Assert.Throws<InvalidOperationException>(() => run.Extend(5, end));
            Assert.False(run.Join(Guid.NewGuid(), end));
        }

        [Fact]
        public void ScheduleCanMoveAndExclusionSurvivesReconnect()
        {
            var run = new TestingSession(new RunOptions("Тест", "ИС", 30, _now.AddMinutes(1), false), _now);
            run.Schedule(_now.AddMinutes(5), _now);
            Assert.True(run.Join(_student, _now.AddMinutes(2)));
            run.Remove(_student);
            Assert.False(run.Join(_student, _now.AddMinutes(3)));
            var other = Guid.NewGuid();
            Assert.True(run.Join(other, _now.AddMinutes(4)));
            run.Advance(_now.AddMinutes(6));
            Assert.Equal(1740, run.Remaining(other, _now.AddMinutes(6)));
            Assert.False(run.Join(Guid.NewGuid(), _now.AddMinutes(6)));
            Assert.False(run.CanReview);
            run.Finish(_now.AddMinutes(7));
            Assert.True(run.CanReview);
            Assert.True(run.CanSubmit(other, _now.AddMinutes(7)));
            run.MarkSubmitted(other);
            Assert.False(run.CanSubmit(other, _now.AddMinutes(7)));
        }
    }
}
