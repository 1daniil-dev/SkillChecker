namespace SkillChecker.Common.Protocol
{
    public sealed record SessionReply(RunState? State, Grade? Review = null);
    public sealed record SessionTest(Guid Id, string Name);

    public enum RunStage { Waiting, Running, Finished }

    public sealed record RunOptions(string Test, string Group, int Minutes, DateTimeOffset? StartAt = null,
        bool AllowLate = true, bool Individual = false, bool ImmediateReview = false);

    public sealed record RunState(Guid Id, RunStage Stage, string Test, string Group, int Minutes,
        int Questions, DateTimeOffset? StartAt, int? SecondsLeft, bool CanReview, DateTimeOffset ServerTime, bool StoppedEarly)
    {
        public const string Leave = "LEAVE_SESSION";
        public const string Command = "TESTING_SESSION";
    }
}
