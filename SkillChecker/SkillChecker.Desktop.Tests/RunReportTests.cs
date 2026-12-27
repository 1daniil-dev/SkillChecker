using SkillChecker.Data;
using SkillChecker.Teacher.Models;

namespace SkillChecker.Desktop.Tests
{
    public class RunReportTests
    {
        private readonly RunParticipant _student = new RunParticipant(Guid.NewGuid(), "Анна", "ИС");

        [Theory]
        [InlineData(0)]
        [InlineData(24)]
        [InlineData(30)]
        public void RosterIncludesParticipantsWithoutSubmissions(int submitted)
        {
            var students = Enumerable.Range(1, 30)
                .Select(i => new RunParticipant(Guid.NewGuid(), "Ученик " + i, "ИС")).ToArray();
            var session = ReportData.Session(students);
            var works = students.Take(submitted).Reverse().Select(s => ReportData.Work(session, s));
            var report = Assert.Single(RunReport.Build(new[] { session }, works));

            Assert.Equal("30", report.Count);
            Assert.Equal(4, report.Questions);
            Assert.Equal(30, report.Options!.Minutes);
            Assert.Equal(students.Select(s => s.Id), report.Entries.Select(e => e.Id));
            Assert.Equal(submitted, report.Entries.Count(e => e.Work != null));
            Assert.All(report.Entries.Take(submitted), e => Assert.Equal(e.Id, e.Work!.ParticipantId));
            Assert.All(report.Entries.Skip(submitted), e => Assert.Null(e.Work));
        }

        [Fact]
        public void SameNameAndGroupDoNotMergeDifferentParticipants()
        {
            var other = _student with { Id = Guid.NewGuid() };
            var session = ReportData.Session(_student, other);
            var work = ReportData.Work(session, other);
            var report = Assert.Single(RunReport.Build(new[] { session }, new[] { work }));
            Assert.Collection(report.Entries,
                first => Assert.Null(first.Work),
                second => Assert.Same(work, second.Work));
        }

        [Fact]
        public void RepeatedTestUsesRunIdAndSortsByStartInsteadOfSubmissionTime()
        {
            var first = ReportData.Session(_student);
            var second = ReportData.Session(_student);
            second.StartedAt = first.StartedAt.AddHours(1);
            var work = ReportData.Work(first, _student);
            work.Date = second.StartedAt.AddHours(1);

            var reports = RunReport.Build(new[] { first, second }, new[] { work });
            Assert.Equal(2, reports.Count);
            Assert.Equal(second.Id, reports[0].Id);
            Assert.Null(Assert.Single(reports[0].Entries).Work);
            Assert.Equal(first.Id, reports[1].Id);
            Assert.Same(work, Assert.Single(reports[1].Entries).Work);
        }

        [Fact]
        public void LegacyRunUsesEarliestWorkAndDoesNotInventParticipantCount()
        {
            var session = ReportData.Session(_student);
            var early = ReportData.Work(session, _student);
            var late = ReportData.Work(session, _student);
            late.Date = early.Date.AddMinutes(1);
            early.ParticipantId = late.ParticipantId = null;
            var independent = ReportData.Work(session, _student);
            independent.RunId = null;

            var report = Assert.Single(RunReport.Build(Array.Empty<RunEntity>(), new[] { late, independent, early }));
            Assert.Null(report.Options);
            Assert.Equal("—", report.Count);
            Assert.Equal(early.Date, report.StartedAt);
            Assert.Equal(2, report.Entries.Count);
            Assert.DoesNotContain(report.Entries, entry => entry.Work == independent);
        }

        [Fact]
        public void UnmatchedWorkCannotReplaceMissingSubmission()
        {
            var session = ReportData.Session(_student);
            var unknown = ReportData.Work(session, _student);
            unknown.ParticipantId = Guid.NewGuid();
            var anonymous = ReportData.Work(session, _student);
            anonymous.ParticipantId = null;
            var report = Assert.Single(RunReport.Build(new[] { session }, new[] { unknown, anonymous }));
            Assert.Null(Assert.Single(report.Entries).Work);
        }
    }
}
