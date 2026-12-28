namespace SkillChecker.Common.Models
{
    public class TestSettings
    {
        public const int MaxMinutes = 24 * 60;
        public static bool IsValidLimit(int minutes) => minutes is >= 1 and <= MaxMinutes;
        public static bool IsValidDuration(int minutes) => minutes == 0 || IsValidLimit(minutes);

        public DateTime? StartTime { get; set; }
        public int TimeMinutes { get; set; }
        public bool Visible { get; set; } = true;
    }
}
