using SkillCheckerServer;

namespace SkillChecker.Tests
{
    public class IndependentAttemptTests
    {
        private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch;

        [Theory]
        [InlineData(1)]
        [InlineData(30)]
        [InlineData(1440)]
        public void DeliveryGraceDoesNotExtendStudentTimer(int minutes)
        {
            var attempt = new IndependentAttempt("Сети", new(), minutes, Start);
            var end = Start.AddMinutes(minutes);
            Assert.Equal(Start, attempt.StartedAt);
            Assert.Equal(end, attempt.Deadline);
            Assert.Equal(minutes * 60, attempt.RemainingSeconds(Start));
            Assert.Equal(1, attempt.RemainingSeconds(end.AddMilliseconds(-1)));
            Assert.Equal(0, attempt.RemainingSeconds(end));
            Assert.False(attempt.IsExpired(end.AddSeconds(10)));
            Assert.True(attempt.IsExpired(end.AddSeconds(10).AddTicks(1)));
        }

        [Fact]
        public void UnlimitedWorkHasNoDeliveryDeadline()
        {
            var attempt = new IndependentAttempt("Сети", new(), 0, Start);
            Assert.Null(attempt.RemainingSeconds(Start.AddDays(1)));
            Assert.Null(attempt.AcceptUntil);
            Assert.False(attempt.IsExpired(Start.AddDays(1)));
        }

        [Fact]
        public void SameTestAndStartTimeDoNotIdentifyAttempt()
        {
            var first = new IndependentAttempt("Сети", new(), 15, Start);
            var second = new IndependentAttempt("Сети", new(), 15, Start);
            Assert.NotEqual(Guid.Empty, first.Id);
            Assert.NotEqual(first.Id, second.Id);
        }
    }
}
