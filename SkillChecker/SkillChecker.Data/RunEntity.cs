using System.Text.Json;
using SkillChecker.Common.Protocol;

namespace SkillChecker.Data
{
    public record RunParticipant(Guid Id, string Name, string Group);
    public record RunDetails(RunOptions Options, int Questions, List<RunParticipant> Participants);

    public class RunEntity
    {
        public Guid Id { get; set; }
        public DateTime StartedAt { get; set; }
        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public RunDetails? Details { get; set; }
        public string Snapshot { get; set; } = "";

        public RunDetails ReadDetails() => Details ?? JsonSerializer.Deserialize<RunDetails>(Snapshot)
            ?? throw new JsonException("Ведомость тестирования пуста.");

        public static void Save(string dbPath, Guid id, DateTime startedAt, RunDetails details)
        {
            using var db = new AppDbContext(dbPath);
            var row = db.Runs.Find(id);
            if (row == null)
            {
                row = new RunEntity { Id = id, StartedAt = startedAt };
                db.Runs.Add(row);
            }
            row.Snapshot = JsonSerializer.Serialize(details);
            db.SaveChanges();
        }
    }
}
