using System.IO;
using ClosedXML.Excel;
using SkillChecker.Common.Models;

namespace SkillChecker.Teacher.Services;

public static class ExcelExportService
{
    public static bool TrySave(Func<string?> choosePath, Func<byte[]> build, Func<string, bool> retry)
    {
        byte[]? workbook = null;
        while (choosePath() is string path)
        {
            workbook ??= build();
            try
            {
                Save(path, workbook);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                string reason = ex switch
                {
                    DirectoryNotFoundException => "Папка не найдена. Выберите другую папку.",
                    PathTooLongException => "Сократите имя файла или выберите другую папку.",
                    UnauthorizedAccessException => "Нет доступа к файлу. Закройте его в Excel или выберите другую папку.",
                    IOException when (ex.HResult & 0xFFFF) is 32 or 33 =>
                        "Файл занят. Закройте его в другой программе или выберите другое имя.",
                    _ => "Ошибка записи. Проверьте свободное место и доступ к папке.\n" + ex.Message
                };
                if (!retry($"{Path.GetFileName(path)}\n\n{reason}")) return false;
            }
        }
        return false;
    }

    public static void Save(string path, byte[] workbook) =>
        ExportFile.Write(path, stream => stream.Write(workbook));

    public static byte[] BuildRun(Models.RunReport report)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Тестирование");
        string[] columns = { "ФИО", "Группа", "Тест", "Дата", "Отвечено", "Верно", "Всего", "Балл, %", "Статус" };
        for (int i = 0; i < columns.Length; i++) sheet.Cell(1, i + 1).Value = columns[i];
        var header = sheet.Range(1, 1, 1, columns.Length);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#83E2C2");
        sheet.SheetView.FreezeRows(1);
        int row = 1;
        foreach (var entry in report.Entries)
        {
            row++;
            sheet.Cell(row, 1).Value = entry.Name;
            sheet.Cell(row, 2).Value = entry.Group;
            sheet.Cell(row, 3).Value = report.Test;
            sheet.Cell(row, 4).Value = report.StartedAt;
            sheet.Cell(row, 4).Style.DateFormat.Format = "dd.mm.yyyy hh:mm";
            sheet.Cell(row, 7).Value = report.Questions;
            sheet.Cell(row, 9).Value = entry.Work == null ? "Нет работы" : "Сдано";
            if (entry.Work is not { } work) continue;
            sheet.Cell(row, 5).Value = work.Answered;
            sheet.Cell(row, 6).Value = work.CorrectAnswers;
            sheet.Cell(row, 8).Value = work.Score;
        }
        sheet.Columns().AdjustToContents();
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public static byte[] BuildExcel(List<TestResult> results)
    {
        using XLWorkbook workbook = new XLWorkbook();
        IXLWorksheet ws = workbook.Worksheets.Add("Результаты");

        ws.Cell(1, 1).Value = "ФИО";
        ws.Cell(1, 2).Value = "Группа";
        ws.Cell(1, 3).Value = "Тест";
        ws.Cell(1, 4).Value = "Дата";
        ws.Cell(1, 5).Value = "Правильно";
        ws.Cell(1, 6).Value = "Всего";
        ws.Cell(1, 7).Value = "Балл %";

        IXLRange headerRange = ws.Range(1, 1, 1, 7);
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#4A90D9");
        headerRange.Style.Font.FontColor = XLColor.White;

        for (int i = 0; i < results.Count; i++)
        {
            int row = i + 2;
            TestResult r = results[i];
            ws.Cell(row, 1).Value = r.StudentName;
            ws.Cell(row, 2).Value = r.Group;
            ws.Cell(row, 3).Value = r.TestName;
            ws.Cell(row, 4).Value = r.Date.ToString("dd.MM.yyyy HH:mm");
            ws.Cell(row, 5).Value = r.CorrectAnswers;
            ws.Cell(row, 6).Value = r.TotalQuestions;
            ws.Cell(row, 7).Value = r.Score;

            if (r.Score >= 70)
                ws.Cell(row, 7).Style.Font.FontColor = XLColor.FromHtml("#2E7D32");
            else if (r.Score >= 40)
                ws.Cell(row, 7).Style.Font.FontColor = XLColor.FromHtml("#F57C00");
            else
                ws.Cell(row, 7).Style.Font.FontColor = XLColor.FromHtml("#D32F2F");
        }

        ws.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return ms.ToArray();
    }
}
