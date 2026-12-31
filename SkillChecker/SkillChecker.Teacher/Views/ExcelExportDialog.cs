using System.Windows;
using Microsoft.Win32;
using SkillChecker.Desktop;
using SkillChecker.Teacher.Services;

namespace SkillChecker.Teacher.Views
{
    internal static class ExcelExportDialog
    {
        public static void Save(Window owner, string fileName, Func<byte[]> build)
        {
            var dialog = new SaveFileDialog
            {
                Filter = "Excel (*.xlsx)|*.xlsx", DefaultExt = ".xlsx", FileName = fileName
            };
            string? ChoosePath() => dialog.ShowDialog(owner) == true ? dialog.FileName : null;

            try
            {
                if (ExcelExportService.TrySave(ChoosePath, build, NoticeWindow.RetrySave))
                    NoticeWindow.Present("Сохранено в " + dialog.FileName, "Экспорт в Excel",
                        MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                NoticeWindow.Present("Не удалось подготовить отчёт. " + ex.Message, "Экспорт в Excel",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
