namespace SkillChecker.Teacher.Models
{
    public class TestInfo
    {
        public string ChoiceLabel => Name + " · " + QuestionCountText;
        public override string ToString() => ChoiceLabel;
        public string Name { get; set; } = "";
        public int QuestionCount { get; set; }
        public string StatusText { get; set; } = "Готов";
        public string DetailsText { get; set; } = "";
        public int StatusLevel { get; set; }

        public DateTime? StartTime { get; set; }
        public int TimeMinutes { get; set; }
        public string StartText => StartTime?.ToString("dd.MM HH:mm") ?? "—";
        public string LimitText => TimeMinutes > 0 ? TimeMinutes + " мин" : "Без лимита";

        public string QuestionCountText { get => "Вопросов: " + QuestionCount; }
    }
}
