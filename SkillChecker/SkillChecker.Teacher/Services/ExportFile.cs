using System.IO;

namespace SkillChecker.Teacher.Services
{
    public static class ExportFile
    {
        public static void Write(string path, Action<Stream> write)
        {
            path = Path.GetFullPath(path);
            // Файл в том же каталоге позволяет заменить документ только после успешной записи.
            string temp = Path.Combine(Path.GetDirectoryName(path)!, Path.GetRandomFileName());
            var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (file) write(file);
                File.Move(temp, path, overwrite: true);
            }
            catch
            {
                File.Delete(temp);
                throw;
            }
        }
    }
}
