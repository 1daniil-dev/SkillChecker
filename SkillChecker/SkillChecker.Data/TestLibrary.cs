using SkillChecker.Common.Models;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace SkillChecker.Data
{
    public sealed class TestLibrary(string folder)
    {
        private string FileFor(string name)
        {
            if (!TestNameRules.IsValid(name)) throw new ArgumentException("Недопустимое название теста.");
            return Path.Combine(folder, name + ".json");
        }

        public IEnumerable<string> Names()
        {
            Directory.CreateDirectory(folder);
            return Directory.GetFiles(folder, "*.json").Select(file => Path.GetFileNameWithoutExtension(file))
                .Where(name => TestNameRules.IsValid(name));
        }

        public bool Exists(string name) => TestNameRules.IsValid(name) && File.Exists(FileFor(name));

        public List<Question> Read(string name, bool validate = true)
        {
            var json = File.ReadAllText(FileFor(name), Encoding.UTF8);
            return validate ? TestDocument.ReadQuestions(json) :
                JsonSerializer.Deserialize<List<Question>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                    ?? throw new JsonException("В файле нет вопросов.");
        }

        public void Save(string name, List<Question> questions)
        {
            var options = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
            File.WriteAllText(FileFor(name), JsonSerializer.Serialize(questions, options), Encoding.UTF8);
        }

        public void Remove(string name) => File.Delete(FileFor(name));

        public void Copy(string name, string target) => File.Copy(FileFor(name), FileFor(target));
    }
}
