using System.IO;
using System.Windows;

namespace SkillChecker.Desktop
{
    internal static class Theme
    {
        private static readonly string AssemblyName = typeof(Theme).Assembly.GetName().Name!;
        private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SkillChecker");
        private static readonly string FilePath = Path.Combine(Folder, AssemblyName + ".theme");
        private static bool _remember;

        public static void Restore()
        {
            _remember = true;
            try
            {
                if (File.Exists(FilePath))
                {
                    string value = File.ReadAllText(FilePath);
                    if (value == "Dark" || value == "Light")
                    {
                        Apply(value);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        public static void Toggle()
        {
            var dictionaries = Application.Current.Resources.MergedDictionaries;
            var palette = dictionaries[0];
            string name = palette.Source.OriginalString.EndsWith("Light.xaml") ? "Dark" : "Light";
            Apply(name);
            if (!_remember) return;
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(FilePath, name);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private static void Apply(string name)
        {
            var dictionaries = Application.Current.Resources.MergedDictionaries;
            dictionaries[0] = new ResourceDictionary
            {
                Source = new Uri($"/{AssemblyName};component/Desktop/{name}.xaml", UriKind.Relative)
            };
        }
    }
}
