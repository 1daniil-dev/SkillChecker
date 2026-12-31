using Microsoft.EntityFrameworkCore.Design;

namespace SkillChecker.Data
{
    public sealed class StorageDesignFactory : IDesignTimeDbContextFactory<StorageContext>
    {
        public StorageContext CreateDbContext(string[] args) => new StorageContext(":memory:");
    }
}
