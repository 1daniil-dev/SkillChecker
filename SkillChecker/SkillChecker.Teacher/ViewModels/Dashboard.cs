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
        public List<ResultRow> Recent { get; } = new List<ResultRow>();
        public int Participants { get; }
        public int Submissions { get; }
        public string Average { get; }
        public List<ScoreBand> Bands { get; } = new List<ScoreBand>
        {
            new ScoreBand("< 50%", "#A46EFF"),
            new ScoreBand("50–<75%", "#389DFF"),
            new ScoreBand("75–<90%", "#4BDBA2"),
            new ScoreBand("≥ 90%", "#FFCA65")
        };

        public Dashboard(IEnumerable<ResultRow> rows)
        {
            var students = new HashSet<(string, string)>();
            double sum = 0;
            foreach (var row in rows)
            {
                if (Recent.Count < 4) Recent.Add(row);
                students.Add((row.StudentName.Trim().ToUpperInvariant(), row.Group.Trim().ToUpperInvariant()));
                sum += row.Score;
                Submissions++;
                int index = row.Score < 50 ? 0 : row.Score < 75 ? 1 : row.Score < 90 ? 2 : 3;
                Bands[index].Count++;
            }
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
