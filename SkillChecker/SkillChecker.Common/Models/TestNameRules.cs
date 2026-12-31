namespace SkillChecker.Common.Models
{
    public static class TestNameRules
    {
        private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
        {
            "schedule", "test_settings"
        };

        private static readonly HashSet<string> Devices = new(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$"
        };

        public static bool IsValid(string name)
        {
            // В Windows имя файла вместе с расширением .json занимает до 255 символов.
            if (string.IsNullOrWhiteSpace(name) || name.Length > 250 || name.EndsWith('.') ||
                name != name.Trim() || Reserved.Contains(name) ||
                name.Any(c => c < ' ' || "<>\":/\\|?*".Contains(c))) return false;

            return !IsDeviceName(name);
        }

        public static bool IsDeviceName(string name)
        {
            // Имена устройств зарезервированы и с дополнительным расширением.
            string stem = name.Split('.', 2)[0].TrimEnd();
            if (Devices.Contains(stem)) return true;
            return stem.Length == 4 && "123456789¹²³".Contains(stem[3]) &&
                (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) ||
                 stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase));
        }
    }
}
