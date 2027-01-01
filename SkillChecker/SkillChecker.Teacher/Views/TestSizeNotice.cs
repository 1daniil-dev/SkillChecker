using System.Windows;
using SkillChecker.Common.Models;
using SkillChecker.Common.Protocol;
using SkillChecker.Data;
using SkillChecker.Desktop;

namespace SkillChecker.Teacher.Views
{
    internal static class TestSizeNotice
    {
        internal static bool Confirm(SqliteLibrary library, List<string> openTests, List<Question> questions,
            ref string name, ref TestSettings? settings)
        {
            string? warning = TestTransferSize.Warning(name, questions);
            if (warning == null) return true;

            bool open = openTests.Contains(name, StringComparer.OrdinalIgnoreCase);
            string target = name;
            if (open)
            {
                int index = 1;
                do
                {
                    string suffix = " (" + index++ + ")";
                    target = name[..Math.Min(name.Length, 250 - suffix.Length)].TrimEnd() + suffix;
                } while (library.Exists(target));
            }
            string prompt = open
                ? $"Сохранить закрытую копию «{target}»? Открытый тест останется без изменений."
                : library.Exists(name)
                    ? "Заменить прежнюю версию и сохранить тест закрытым? Учащиеся не смогут начать его."
                    : "Сохранить тест закрытым? Его можно будет отредактировать позже.";
            if (NoticeWindow.Present(warning + "\n\n" + prompt, "Размер теста",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return false;

            settings ??= library.Settings().GetValueOrDefault(name) ?? new TestSettings();
            settings.Visible = false;
            name = target;
            return true;
        }
    }
}
