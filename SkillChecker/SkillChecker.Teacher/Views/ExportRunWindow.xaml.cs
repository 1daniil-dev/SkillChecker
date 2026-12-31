using System.Globalization;
using System.Windows;
using SkillChecker.Teacher.Models;

namespace SkillChecker.Teacher.Views
{
    public partial class ExportRunWindow : Window
    {
        public string FileName => NameEditor.FileName;

        public ExportRunWindow(RunReport report)
        {
            InitializeComponent();
            TestTitle.Text = report.Test;
            TestTitle.ToolTip = report.Test;
            GroupLabel.Text = report.Group;
            GroupLabel.ToolTip = report.Group;
            string date = report.StartedAt.ToString("d MMMM yyyy", CultureInfo.GetCultureInfo("ru-RU"));
            string count = ExportGroupItem.FormatCount(report.Entries.Count, "участник", "участника", "участников");
            RunInfo.Text = $" · {date} · {count}";

            NameEditor.ValidityChanged += () => ExportButton.IsEnabled = NameEditor.IsValid;
            NameEditor.SetParts(ExcelFileName.ForRun(report));
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            if (NameEditor.IsValid) DialogResult = true;
        }
    }
}
