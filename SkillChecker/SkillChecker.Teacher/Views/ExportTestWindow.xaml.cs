using System.Windows;

namespace SkillChecker.Teacher.Views
{
    public partial class ExportTestWindow : Window
    {
        public ExportTestWindow(string name, int count)
        {
            InitializeComponent();
            Heading.Text = name;
            CountLabel.Text = $"Вопросов: {count}";
        }

        private void Export_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    }
}
