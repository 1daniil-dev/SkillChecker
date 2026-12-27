using SkillChecker.Common.Protocol;
using SkillChecker.Data;

namespace SkillChecker.Teacher.Models
{
    public record RunEntry(Guid Id, string Name, string Group, ResultRow? Work);

    public class RunReport
    {
        public Guid Id { get; }
        public string Test { get; }
        public string Group { get; }
        public DateTime StartedAt { get; }
        public int Questions { get; }
        public RunOptions? Options { get; }
        public string Date => StartedAt.ToString("dd.MM.yyyy");
        public string Count => Options == null ? "—" : Entries.Count.ToString();
        public List<RunEntry> Entries { get; } = new();

        private RunReport(RunEntity run, IEnumerable<ResultRow> results)
        {
            var details = run.ReadDetails();
            Id = run.Id;
            StartedAt = run.StartedAt;
            Questions = details.Questions;
            Options = details.Options;
            Test = Options.Test;
            Group = Options.Group;
            var works = results.Where(row => row.ParticipantId.HasValue)
                .ToLookup(row => row.ParticipantId!.Value);
            foreach (var member in details.Participants)
                Entries.Add(new RunEntry(member.Id, member.Name, member.Group, works[member.Id].FirstOrDefault()));
        }

        private RunReport(IGrouping<Guid, ResultRow> legacy)
        {
            var row = legacy.First();
            Id = legacy.Key;
            Test = row.TestName;
            Group = row.Group;
            Questions = row.TotalQuestions;
            StartedAt = legacy.Min(work => work.Date);
            foreach (var work in legacy)
                Entries.Add(new RunEntry(Guid.Empty, work.StudentName, work.Group, work));
        }

        public static List<RunReport> Build(IEnumerable<RunEntity> runs, IEnumerable<ResultRow> results)
        {
            var works = results.Where(row => row.RunId.HasValue).ToLookup(row => row.RunId!.Value);
            var reports = new List<RunReport>();
            var known = new HashSet<Guid>();
            foreach (var run in runs)
            {
                reports.Add(new RunReport(run, works[run.Id]));
                known.Add(run.Id);
            }
            foreach (var legacy in works)
                if (!known.Contains(legacy.Key)) reports.Add(new RunReport(legacy));
            return reports.OrderByDescending(report => report.StartedAt).ToList();
        }
    }
}
