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
        }
    }
}
