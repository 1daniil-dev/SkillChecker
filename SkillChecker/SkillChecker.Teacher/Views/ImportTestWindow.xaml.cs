using System.Windows;

namespace SkillChecker.Teacher.Views
{
    public partial class ImportTestWindow : Window
    {
        public bool CreateCopy { get; private set; }

        public ImportTestWindow(string name)
        {
            InitializeComponent();
            Heading.Text = $"Тест «{name}» уже существует";
        }

        private void Replace_Click(object sender, RoutedEventArgs e) => DialogResult = true;

        private void Copy_Click(object sender, RoutedEventArgs e)
        {
            CreateCopy = true;
            DialogResult = true;
        }
    }
}
