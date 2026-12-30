using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SkillChecker.Data;

namespace SkillChecker.Tests
{
    public sealed class StorageBootstrapTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("SkillChecker-Storage-").FullName;
        private string DatabasePath => Path.Combine(_folder, StorageBootstrap.FileName);

        [Fact]
        public void FreshInstallationIgnoresOldFilesAndDoesNotRecreateLostDatabase()
        {
            var old = Path.Combine(_folder, "skillchecker.db");
            File.WriteAllText(old, "старые данные");
            StorageBootstrap.Initialize(DatabasePath);
            using (var db = new StorageContext(DatabasePath))
            {
                Assert.Empty(db.Tests);
                Assert.Empty(db.Results);
                Assert.Empty(db.Database.GetPendingMigrations());
                SqliteConnection.ClearPool((SqliteConnection)db.Database.GetDbConnection());
            }
            File.Move(DatabasePath, DatabasePath + ".moved");
            Assert.Throws<IOException>(() => StorageBootstrap.Initialize(DatabasePath));
            Assert.Equal("старые данные", File.ReadAllText(old));
        }

        [Fact]
        public void UpgradesPopulatedLibraryOnlyOnce()
        {
            using (var db = new StorageContext(DatabasePath))
            {
                db.GetService<IMigrator>().Migrate(db.Database.GetMigrations().First());
                db.Tests.Add(new TestRow { Name = "Сети", NameKey = "СЕТИ" });
                db.SaveChanges();
            }
            StorageBootstrap.Initialize(DatabasePath);
            StorageBootstrap.Initialize(DatabasePath);
            using var updated = new StorageContext(DatabasePath);
            Assert.Equal("Сети", Assert.Single(updated.Tests).Name);
            Assert.Empty(updated.Database.GetPendingMigrations());
            Assert.Single(Directory.GetFiles(_folder, "*.bak"));
        }

        public void Dispose()
        {
            using var db = new StorageContext(DatabasePath);
            SqliteConnection.ClearPool((SqliteConnection)db.Database.GetDbConnection());
            Directory.Delete(_folder, true);
        }
    }
}
