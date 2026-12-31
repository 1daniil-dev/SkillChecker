using System.IO;
using System.Text;

namespace SkillChecker.Teacher.Services
{
    public static class TestExportService
    {
        public static void Save(string path, string json)
        {
            ExportFile.Write(path, stream =>
            {
                using var writer = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true);
                writer.Write(json);
            });
        }
    }
}
