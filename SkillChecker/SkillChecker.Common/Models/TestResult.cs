using System.Text.Json.Serialization;

namespace SkillChecker.Common.Models
{
    public class StudentAnswer
    {
        public string QuestionText { get; set; } = "";
        public int SelectedIndex { get; set; } = -1;
        public List<string>? Options { get; set; }
        public List<int> CorrectIndices { get; set; } = new List<int>();
        public int CorrectIndex { get; set; }
        public bool IsCorrect { get; set; }
        public string QuestionType { get; set; } = QuestionTypes.Single;
        public List<int> SelectedIndices { get; set; } = new List<int>();
        public string TextAnswer { get; set; } = "";
        public List<string> AcceptableAnswers { get; set; } = new List<string>();
    }

    public class TestResult
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? SubmissionFingerprint { get; set; }
        public Guid? RunId { get; set; }
        public Guid? ParticipantId { get; set; }
        public string StudentName { get; set; } = "";
        public string Group { get; set; } = "";
        public string TestName { get; set; } = "";
        public DateTime Date { get; set; } = DateTime.Now;
        public int TotalQuestions { get; set; }
        public int CorrectAnswers { get; set; }
        public double Score { get; set; }
        public List<StudentAnswer> Answers { get; set; } = new List<StudentAnswer>();
    }
}
