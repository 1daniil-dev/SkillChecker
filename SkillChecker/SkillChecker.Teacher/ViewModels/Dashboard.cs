using System.Windows.Media;
using SkillChecker.Teacher.Models;

namespace SkillChecker.Teacher.ViewModels
{
    public sealed class ScoreBand
    {
        public string Label { get; }
        public string Color { get; }
        public int Count { get; internal set; }
        public DoubleCollection Pattern { get; internal set; } = new DoubleCollection();
        public double Offset { get; internal set; }

        public ScoreBand(string label, string color)
        {
            Label = label;
            Color = color;
        }
    }

    public sealed class Dashboard
    {
        public List<ResultRow> Rows { get; } = new List<ResultRow>();
        public string GroupLabel { get; }
        public int Participants { get; }
        public int Submissions { get; }
        public string Average { get; }
        public List<ScoreBand> Bands { get; } = new List<ScoreBand>
        {
            new ScoreBand("≥ 90%", "#83E2C2"),
            new ScoreBand("75–<90%", "#84B1CA"),
            new ScoreBand("50–<75%", "#AB9ACB"),
            new ScoreBand("< 50%", "#D99F82")
        };

        public Dashboard(IEnumerable<ResultRow> rows)
        {
            var students = new HashSet<(string, string)>();
            var groups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            double sum = 0;
            foreach (var row in rows)
            {
                Rows.Add(row);
                groups.Add(row.Group.Trim());
                students.Add((row.StudentName.Trim().ToUpperInvariant(), row.Group.Trim().ToUpperInvariant()));
                sum += row.Score;
                Submissions++;
                int index = row.Score < 50 ? 3 : row.Score < 75 ? 2 : row.Score < 90 ? 1 : 0;
                Bands[index].Count++;
            }
            Rows.Sort((left, right) => right.Date.CompareTo(left.Date));
            for (int i = 0; i < Rows.Count; i++) Rows[i].Position = i + 1;
            GroupLabel = groups.Count == 1 && !groups.Contains("") ? Rows[0].Group : "Все группы";
            Participants = students.Count;
            Average = Submissions == 0 ? "—" : (sum / Submissions).ToString("0.#") + "%";

            double circumference = Math.PI * (189.155 - 30) / 30;
            double offset = 0;
            foreach (var band in Bands)
            {
                double share = Submissions == 0 ? 0 : circumference * band.Count / Submissions;
                band.Pattern = new DoubleCollection { share, Math.Max(0, circumference - share) };
                band.Offset = -offset;
                offset += share;
            }
        }
    }
}
