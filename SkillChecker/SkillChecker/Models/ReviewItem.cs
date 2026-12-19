namespace SkillChecker.ViewModels
{
    public class ReviewItem
    {
        public string Number { get; set; } = "";
        public string QuestionText { get; set; } = "";
        public bool IsAnswered { get; set; }
        public bool IsCurrent { get; set; }
        public bool IsFlagged { get; set; }
        public string ReviewText => IsFlagged ? "⚑  " + QuestionText : QuestionText;
        public int Index { get; set; }
        public string ReviewAccessibilityName { get; set; } = "";
    }
}
