using SkillChecker.Common.Models;
using SkillChecker.Data;

namespace SkillChecker.Teacher.Models
{
    public class ResultRow
    {
        private int? SavedAnswered { get; init; }

        public static ResultRow FromHistory(WorkSummary work) => new()
        {
            RunId = work.RunId, ParticipantId = work.ParticipantId, StudentName = work.StudentName,
            Group = work.Group, TestName = work.TestName, SubmissionId = work.SubmissionId,
            Date = DateTime.SpecifyKind(work.Date, DateTimeKind.Utc).ToLocalTime(),
            Score = work.Score, CorrectAnswers = work.CorrectAnswers, TotalQuestions = work.TotalQuestions,
            SavedAnswered = work.Answered
        };

        public Guid? ParticipantId { get; set; }
        public Guid? RunId { get; set; }
        public string StudentName { get; set; } = "";
        public string Group { get; set; } = "";
        public string TestName { get; set; } = "";
        public DateTime Date { get; set; }
        public double Score { get; set; }
        public int CorrectAnswers { get; set; }
        public int TotalQuestions { get; set; }
        public Guid SubmissionId { get; set; }
        public List<StudentAnswer> Answers { get; set; } = new List<StudentAnswer>();

        public int Answered => SavedAnswered ?? Answers.Count(a =>
            a.SelectedIndex >= 0 || a.SelectedIndices.Count != 0 || !string.IsNullOrWhiteSpace(a.TextAnswer));
        public int Position { get; set; }
        public string DateText { get => Date.ToString("dd.MM HH:mm"); }
        public string ScoreText { get => Score.ToString("0.#") + "%"; }
        public string CorrectText { get => CorrectAnswers + " / " + TotalQuestions; }

        public int ScoreLevel
        {
            get
            {
                if (Score >= 70)
                {
                    return 2;
                }
                if (Score >= 40)
                {
                    return 1;
                }
                return 0;
            }
        }
    }
}
