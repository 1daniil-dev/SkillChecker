namespace SkillChecker.Data
{
    public sealed class TestRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string NameKey { get; set; } = "";
        public DateTime? StartTime { get; set; }
        public int TimeMinutes { get; set; }
        public bool Visible { get; set; }
        public DateTime? ArchivedAt { get; set; }
        public List<VersionRow> Versions { get; set; } = [];
    }

    public sealed class VersionRow
    {
        public int Id { get; set; }
        public int TestId { get; set; }
        public int Number { get; set; }
        public DateTime CreatedAt { get; set; }
        public List<QuestionRow> Questions { get; set; } = [];
    }

    public sealed class QuestionRow
    {
        public int Id { get; set; }
        public int TestVersionId { get; set; }
        public int Position { get; set; }
        public string Text { get; set; } = "";
        public string Type { get; set; } = "";
        public List<OptionRow> Options { get; set; } = [];
        public List<AcceptedRow> Accepted { get; set; } = [];
    }

    public sealed class OptionRow
    {
        public int Id { get; set; }
        public int QuestionId { get; set; }
        public int Position { get; set; }
        public string Text { get; set; } = "";
        public bool IsCorrect { get; set; }
    }

    public sealed class AcceptedRow
    {
        public int Id { get; set; }
        public int QuestionId { get; set; }
        public int Position { get; set; }
        public string Text { get; set; } = "";
    }
}
