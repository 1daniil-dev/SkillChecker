namespace SkillChecker.Data
{
    public sealed class HistoryStore(string dbPath, string resultsFolder)
    {
        public List<ResultEntity> Results()
        {
            using var db = new AppDbContext(dbPath);
            return db.Results.ToList();
        }

        public List<RunEntity> Runs()
        {
            using var db = new AppDbContext(dbPath);
            return db.Runs.ToList();
        }

        public void Delete(string file)
        {
            using var db = new AppDbContext(dbPath);
            var row = db.Results.FirstOrDefault(r => r.SourceFile == file);
            if (row == null) return;
            if (file.Length > 0) File.Delete(Path.Combine(resultsFolder, file));
            db.Results.Remove(row);
            db.SaveChanges();
        }

        public void Clear()
        {
            if (Directory.Exists(resultsFolder))
            {
                foreach (string file in Directory.GetFiles(resultsFolder, "*.json")) File.Delete(file);
            }

            using var db = new AppDbContext(dbPath);
            db.Results.RemoveRange(db.Results);
            db.Runs.RemoveRange(db.Runs);
            db.SaveChanges();
        }
    }
}
