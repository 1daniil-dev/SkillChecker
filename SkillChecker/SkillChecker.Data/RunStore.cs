using Microsoft.EntityFrameworkCore;
using SkillChecker.Common.Protocol;

namespace SkillChecker.Data
{
    public sealed class RunStore(string path)
    {
        public void Save(Guid id, int versionId, DateTime startedAt, RunDetails details)
        {
            using var db = new StorageContext(path);
            var run = db.Runs.Include(r => r.Participants).SingleOrDefault(r => r.Id == id);
            var options = details.Options;
            if (run == null)
            {
                run = new RunRow
                {
                    Id = id, TestVersionId = versionId, StartedAt = startedAt.ToUniversalTime(),
                    TestName = options.Test, Group = options.Group, StartAt = options.StartAt?.UtcDateTime,
                    AllowLate = options.AllowLate, Individual = options.Individual,
                    ImmediateReview = options.ImmediateReview, QuestionCount = details.Questions
                };
                db.Runs.Add(run);
            }
            if (run.TestVersionId != versionId) throw new InvalidOperationException("Версия теста изменилась.");
            run.Minutes = options.Minutes;
            var members = run.Participants.ToDictionary(p => p.ParticipantId);
            int position = 0;
            foreach (var member in details.Participants)
            {
                if (!members.Remove(member.Id, out var participant))
                {
                    participant = new ParticipantRow { ParticipantId = member.Id };
                    run.Participants.Add(participant);
                }
                participant.Name = member.Name;
                participant.Group = member.Group;
                participant.Position = position++;
            }
            db.RunParticipants.RemoveRange(members.Values);
            db.SaveChanges();
        }

        public List<RunRow> All()
        {
            using var db = new StorageContext(path);
            return db.Runs.AsNoTracking().Include(r => r.Participants).ToList();
        }

        public static RunDetails Details(RunRow run)
        {
            DateTimeOffset? start = run.StartAt.HasValue
                ? new DateTimeOffset(DateTime.SpecifyKind(run.StartAt.Value, DateTimeKind.Utc)).ToLocalTime() : null;
            var options = new RunOptions(run.TestName, run.Group, run.Minutes, start,
                run.AllowLate, run.Individual, run.ImmediateReview);
            return new RunDetails(options, run.QuestionCount, run.Participants.OrderBy(p => p.Position)
                .Select(p => new RunParticipant(p.ParticipantId, p.Name, p.Group)).ToList());
        }
    }
}
