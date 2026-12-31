using System.IO;
using System.Text;

namespace SkillChecker.Teacher.Services
{
    public static class TestExportService
    {
        public static void Save(string path, string json)
        {
            path = Path.GetFullPath(path);
            string temp = Path.Combine(Path.GetDirectoryName(path)!, Path.GetRandomFileName());
            var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (file)
                using (var writer = new StreamWriter(file, Encoding.UTF8))
                    writer.Write(json);

                File.Move(temp, path, true);
            }
            catch
            {
                File.Delete(temp);
                throw;
            }
        }
    }
}
