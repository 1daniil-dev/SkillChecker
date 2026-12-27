using Microsoft.EntityFrameworkCore;

namespace SkillChecker.Data
{
    public static class DatabaseInitializer
    {
        private static readonly object _lock = new object();

        public static void EnsureCreated(string dbPath)
        {
            lock (_lock)
            {
                using (AppDbContext db = new AppDbContext(dbPath))
                {
                    db.Database.EnsureCreated();
                    db.Database.OpenConnection();
                    db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS Runs (Id TEXT NOT NULL PRIMARY KEY, StartedAt TEXT NOT NULL, Snapshot TEXT NOT NULL)");
                    using var command = db.Database.GetDbConnection().CreateCommand();
                    command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Results') WHERE name = 'RunId'";
                    if (Convert.ToInt32(command.ExecuteScalar()) == 0)
                        db.Database.ExecuteSqlRaw("ALTER TABLE Results ADD COLUMN RunId TEXT NULL");
                    command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Results') WHERE name = 'ParticipantId'";
                    if (Convert.ToInt32(command.ExecuteScalar()) == 0)
                        db.Database.ExecuteSqlRaw("ALTER TABLE Results ADD COLUMN ParticipantId TEXT NULL");
                }
            }
        }
    }
}
