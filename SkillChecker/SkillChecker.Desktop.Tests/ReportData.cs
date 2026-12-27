using System.Text.Json;
using SkillChecker.Common.Protocol;
using SkillChecker.Data;
using SkillChecker.Teacher.Models;

namespace SkillChecker.Desktop.Tests
{
    internal static class ReportData
    {
        public static RunEntity Session(params RunParticipant[] participants)
        {
            var options = new RunOptions("Сети", "ИС", 30);
            return new RunEntity
            {
                Id = Guid.NewGuid(),
                StartedAt = new DateTime(2030, 10, 25, 10, 15, 0),
                Snapshot = JsonSerializer.Serialize(new RunDetails(options, 4, participants.ToList()))
            };
        }

        public static ResultRow Work(RunEntity session, RunParticipant student) => new ResultRow
        {
            RunId = session.Id,
            ParticipantId = student.Id,
            StudentName = student.Name,
            Group = student.Group,
            TestName = "Сети",
            Date = session.StartedAt.AddMinutes(10),
            TotalQuestions = 4
        };
    }
}
