namespace SkillChecker.Data
{
    public sealed class WorkRow
    {
        public int Id { get; set; }
        public int TestVersionId { get; set; }
        public Guid? RunId { get; set; }
        public Guid? ParticipantId { get; set; }
        public string StudentName { get; set; } = "";
        public string Group { get; set; } = "";
        public string TestName { get; set; } = "";
        public DateTime Date { get; set; }
        public int TotalQuestions { get; set; }
        public int CorrectAnswers { get; set; }
        public double Score { get; set; }
        public Guid SubmissionId { get; set; }
        public string? SubmissionFingerprint { get; set; }
        public List<WorkAnswerRow> Answers { get; set; } = [];
    }

    public sealed class WorkAnswerRow
    {
        public int Id { get; set; }
        public int ResultId { get; set; }
        public int QuestionId { get; set; }
        public QuestionRow Question { get; set; } = null!;
        public int Position { get; set; }
        public string TextAnswer { get; set; } = "";
        public bool IsCorrect { get; set; }
        public List<SelectionRow> Selections { get; set; } = [];
    }

    public sealed class SelectionRow
    {
        public int StudentAnswerId { get; set; }
        public int QuestionOptionId { get; set; }
        public int Position { get; set; }
    }

    public sealed class RemovedSubmission
    {
        public Guid Id { get; set; }
    }
}
