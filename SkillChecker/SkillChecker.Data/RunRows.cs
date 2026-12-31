namespace SkillChecker.Data
{
    public sealed class RunRow
    {
        public Guid Id { get; set; }
        public int TestVersionId { get; set; }
        public DateTime StartedAt { get; set; }
        public string TestName { get; set; } = "";
        public string Group { get; set; } = "";
        public int Minutes { get; set; }
        public DateTime? StartAt { get; set; }
        public bool AllowLate { get; set; }
        public bool Individual { get; set; }
        public bool ImmediateReview { get; set; }
        public int QuestionCount { get; set; }
        public List<ParticipantRow> Participants { get; set; } = [];
    }

    public sealed class ParticipantRow
    {
        public Guid RunId { get; set; }
        public Guid ParticipantId { get; set; }
        public string Name { get; set; } = "";
        public string Group { get; set; } = "";
        public int Position { get; set; }
    }
}
