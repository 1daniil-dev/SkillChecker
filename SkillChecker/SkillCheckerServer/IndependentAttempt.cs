using SkillChecker.Common.Models;

namespace SkillCheckerServer
{
    public sealed class IndependentAttempt
    {
        public Guid Id { get; } = Guid.NewGuid();
        public bool RequiresId { get; init; }
        public string Test { get; }
        public List<Question> Questions { get; }
        public int? VersionId => (Questions as SkillChecker.Data.VersionQuestions)?.VersionId;
        public int Minutes { get; }
        public DateTimeOffset StartedAt { get; }
        public DateTimeOffset? Deadline { get; }
        public DateTimeOffset? AcceptUntil => Deadline?.AddSeconds(10);

        public IndependentAttempt(string test, List<Question> questions, int minutes, DateTimeOffset now)
        {
            if (!TestSettings.IsValidDuration(minutes)) throw new ArgumentOutOfRangeException(nameof(minutes));
            Test = test;
            Questions = questions;
            Minutes = minutes;
            StartedAt = now;
            Deadline = minutes == 0 ? null : now.AddMinutes(minutes);
        }

        public int? RemainingSeconds(DateTimeOffset now) => Deadline is DateTimeOffset end
            ? Math.Clamp((int)Math.Ceiling((end - now).TotalSeconds), 0, Minutes * 60)
            : null;

        public bool IsExpired(DateTimeOffset now) => AcceptUntil < now;
    }
}
