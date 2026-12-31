using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace SkillChecker.Data
{
    public static class StorageBootstrap
    {
        public const string FileName = "skillchecker-storage.db";
        private static readonly object Gate = new();

        public static void Initialize(string path)
        {
            lock (Gate)
            {
                string folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
                Directory.CreateDirectory(folder);
                using var guard = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                string marker = path + ".initialized";
                bool known = File.Exists(marker);
                if (known && !File.Exists(path))
                    throw new IOException("Рабочая база не найдена. Проверьте папку данных: " + folder);
                using var db = new StorageContext(path);
                if (File.Exists(path))
                {
                    if (new FileInfo(path).Length == 0 && known) throw new IOException("Рабочая база пуста.");
                    var applied = db.Database.GetAppliedMigrations().ToArray();
                    var migrations = db.Database.GetMigrations().ToArray();
                    if (!applied.SequenceEqual(migrations.Take(applied.Length)) || (known && applied.Length == 0))
                        throw new InvalidOperationException("Неизвестная версия базы данных.");
                    if (applied.Length == 0 && db.Database.SqlQueryRaw<long>(
                        "SELECT COUNT(*) AS Value FROM sqlite_master WHERE type = 'table' AND name NOT GLOB '__EF*'").Single() != 0)
                        throw new InvalidOperationException("Файл содержит другую базу данных.");
                    if (applied.Length > 0 && applied.Length < migrations.Length)
                        Backup(db, path);
                }

                db.Database.Migrate();
                if (!known) File.WriteAllText(marker, "SkillChecker");
            }
        }

        public static void Release(string path)
        {
            using var db = new StorageContext(path);
            SqliteConnection.ClearPool((SqliteConnection)db.Database.GetDbConnection());
        }

        private static void Backup(StorageContext db, string path)
        {
            string target = path + "." + Guid.NewGuid().ToString("N") + ".bak";
            using var copy = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = target, Pooling = false }.ToString());
            copy.Open();
            db.Database.OpenConnection();
            try
            {
                ((SqliteConnection)db.Database.GetDbConnection()).BackupDatabase(copy);
                using var check = copy.CreateCommand();
                check.CommandText = "PRAGMA integrity_check";
                if (check.ExecuteScalar() as string != "ok") throw new IOException("Не удалось проверить резервную копию.");
            }
            finally
            {
                db.Database.CloseConnection();
            }
        }
    }
}
