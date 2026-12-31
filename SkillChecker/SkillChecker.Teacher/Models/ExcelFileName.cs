using System.Globalization;
using System.IO;
using SkillChecker.Common.Models;

namespace SkillChecker.Teacher.Models
{
    public sealed record ExcelFileName(string? Group, string? Test, DateTime? Date)
    {
        private const int MaxLength = 250; // Ещё пять символов занимает .xlsx.
        private static readonly char[] Invalid = Path.GetInvalidFileNameChars();

        public static ExcelFileName ForRun(RunReport report) =>
            new(report.Group.Trim(), report.Test.Trim(), report.StartedAt.Date);

        public static ExcelFileName ForSelection(IReadOnlyList<TestResult> rows)
        {
            if (rows.Count == 0) return new(null, null, null);
            string? group = rows[0].Group.Trim();
            string? test = rows[0].TestName.Trim();
            DateTime? date = rows[0].Date.Date;
            foreach (var row in rows)
            {
                if (!string.Equals(group, row.Group.Trim(), StringComparison.OrdinalIgnoreCase)) group = null;
                if (!string.Equals(test, row.TestName.Trim(), StringComparison.OrdinalIgnoreCase)) test = null;
                if (date != row.Date.Date) date = null;
            }
            return new(group == "" ? null : group, test == "" ? null : test, date);
        }

        public string Build(bool group = true, bool test = true, bool date = true)
        {
            var parts = new List<string>();
            if (group && !string.IsNullOrWhiteSpace(Group)) parts.Add(Group);
            if (test && !string.IsNullOrWhiteSpace(Test)) parts.Add(Test);
            if (date && Date.HasValue) parts.Add(Date.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture));
            if (parts.Count == 0) return "Результаты тестирования";

            string name = string.Join(" — ", parts);
            foreach (char c in Invalid) name = name.Replace(c, '_');
            if (TestNameRules.IsDeviceName(name)) name = "_" + name;

            // При сокращении сохраняем дату и не разрываем пару UTF-16.
            string suffix = date && Date.HasValue && parts.Count > 1 ? " — " + parts[^1] : "";
            if (name.Length > MaxLength)
            {
                int end = MaxLength - suffix.Length;
                if (char.IsHighSurrogate(name[end - 1])) end--;
                name = name[..end].TrimEnd() + suffix;
            }
            name = name.TrimEnd(' ', '.');
            while (name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) name = name[..^5].TrimEnd(' ', '.');
            return string.IsNullOrWhiteSpace(name) ? "Результаты тестирования" : name;
        }

        public static string? Error(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Введите имя файла.";
            if (name.Length > MaxLength) return "Сократите имя до 250 символов.";
            if (name.IndexOfAny(Invalid) >= 0) return "В имени есть недопустимые символы.";
            if (name != name.Trim() || name.EndsWith('.')) return "Уберите пробелы по краям и точку в конце.";
            if (TestNameRules.IsDeviceName(name)) return "Это имя зарезервировано Windows.";
            if (name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) return "Расширение .xlsx добавляется автоматически.";
            return null;
        }
    }
}
