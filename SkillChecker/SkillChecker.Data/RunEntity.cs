using SkillChecker.Common.Protocol;

namespace SkillChecker.Data
{
    public record RunParticipant(Guid Id, string Name, string Group);
    public record RunDetails(RunOptions Options, int Questions, List<RunParticipant> Participants);

    public class RunEntity
    {
        public Guid Id { get; set; }
        public DateTime StartedAt { get; set; }
        public required RunDetails Details { get; init; }
    }
}
