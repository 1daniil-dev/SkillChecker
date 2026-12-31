using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace SkillChecker.Data
{
    public sealed class StorageContext(string path) : DbContext
    {
        public DbSet<TestRow> Tests => Set<TestRow>();
        public DbSet<VersionRow> TestVersions => Set<VersionRow>();
        public DbSet<QuestionRow> Questions => Set<QuestionRow>();
        public DbSet<OptionRow> QuestionOptions => Set<OptionRow>();
        public DbSet<AcceptedRow> AcceptedAnswers => Set<AcceptedRow>();

        public DbSet<RunRow> Runs => Set<RunRow>();
        public DbSet<ParticipantRow> RunParticipants => Set<ParticipantRow>();

        public DbSet<WorkRow> Results => Set<WorkRow>();
        public DbSet<WorkAnswerRow> StudentAnswers => Set<WorkAnswerRow>();
        public DbSet<SelectionRow> SelectedOptions => Set<SelectionRow>();
        public DbSet<RemovedSubmission> RemovedSubmissions => Set<RemovedSubmission>();

        protected override void OnConfiguring(DbContextOptionsBuilder options)
        {
            options.UseSqlite(new SqliteConnectionStringBuilder
            {
                DataSource = path,
                ForeignKeys = true,
                DefaultTimeout = 5
            }.ToString());
        }

        protected override void OnModelCreating(ModelBuilder model)
        {
            var tests = model.Entity<TestRow>();
            tests.HasIndex(t => t.NameKey).IsUnique().HasFilter("ArchivedAt IS NULL");
            tests.ToTable(t => t.HasCheckConstraint("CK_Tests_Time", "TimeMinutes BETWEEN 0 AND 1440"));
            tests.HasMany(t => t.Versions).WithOne().HasForeignKey(v => v.TestId);
            var versions = model.Entity<VersionRow>();
            versions.HasIndex(v => new { v.TestId, v.Number }).IsUnique();
            versions.HasMany(v => v.Questions).WithOne().HasForeignKey(q => q.TestVersionId);
            var questions = model.Entity<QuestionRow>();
            questions.HasIndex(q => new { q.TestVersionId, q.Position }).IsUnique();
            questions.HasMany(q => q.Options).WithOne().HasForeignKey(o => o.QuestionId);
            questions.HasMany(q => q.Accepted).WithOne().HasForeignKey(a => a.QuestionId);
            model.Entity<OptionRow>().HasIndex(o => new { o.QuestionId, o.Position }).IsUnique();
            model.Entity<AcceptedRow>().HasIndex(a => new { a.QuestionId, a.Position }).IsUnique();

            var runs = model.Entity<RunRow>();
            runs.HasOne<VersionRow>().WithMany().HasForeignKey(r => r.TestVersionId).OnDelete(DeleteBehavior.Restrict);
            runs.HasMany(r => r.Participants).WithOne().HasForeignKey(p => p.RunId);
            model.Entity<ParticipantRow>().HasKey(p => new { p.RunId, p.ParticipantId });

            var results = model.Entity<WorkRow>();
            results.HasIndex(w => w.SubmissionId).IsUnique();
            results.HasIndex(w => w.Date);
            results.HasOne<VersionRow>().WithMany().HasForeignKey(w => w.TestVersionId).OnDelete(DeleteBehavior.Restrict);
            results.HasOne<ParticipantRow>().WithMany().HasForeignKey(w => new { w.RunId, w.ParticipantId })
                .OnDelete(DeleteBehavior.Restrict);
            results.ToTable(t => t.HasCheckConstraint("CK_Results_Participant", "(RunId IS NULL) = (ParticipantId IS NULL)"));
            results.HasMany(w => w.Answers).WithOne().HasForeignKey(a => a.ResultId);
            var answers = model.Entity<WorkAnswerRow>();
            answers.HasIndex(a => new { a.ResultId, a.Position }).IsUnique();
            answers.HasOne(a => a.Question).WithMany().HasForeignKey(a => a.QuestionId).OnDelete(DeleteBehavior.Restrict);
            answers.HasMany(a => a.Selections).WithOne().HasForeignKey(s => s.StudentAnswerId);
            var choices = model.Entity<SelectionRow>();
            choices.HasKey(s => new { s.StudentAnswerId, s.QuestionOptionId });
            choices.HasOne<OptionRow>().WithMany().HasForeignKey(s => s.QuestionOptionId).OnDelete(DeleteBehavior.Restrict);
        }
    }
}
