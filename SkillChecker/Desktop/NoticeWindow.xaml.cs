using System.Windows;

namespace SkillChecker.Desktop
{
    internal partial class NoticeWindow : Window
    {
        private NoticeWindow()
        {
            InitializeComponent();
        }

        public static MessageBoxResult Present(string message, string title, MessageBoxButton buttons, MessageBoxImage image)
        {
            bool confirm = buttons == MessageBoxButton.YesNo;
            NoticeWindow window = new NoticeWindow();
            foreach (Window candidate in Application.Current.Windows)
            {
                if (candidate.IsActive && candidate.IsVisible)
                {
                    window.Owner = candidate;
                    window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                    break;
                }
            }

            window.Title = title;
            window.Heading.Text = title == "SkillChecker" && confirm ? "Подтверждение" : title;
            window.Description.Text = message;
            if (image == MessageBoxImage.Error || image == MessageBoxImage.Warning)
            {
                window.Symbol.Text = "\uE7BA";
                window.Symbol.SetResourceReference(ForegroundProperty, image == MessageBoxImage.Error ? "Bad" : "Gold");
            }
            if (confirm)
            {
                window.Accept.Content = "Да";
                window.Cancel.IsDefault = true;
                window.Loaded += (_, _) => window.Cancel.Focus();
            }
            else
            {
                window.Cancel.Visibility = Visibility.Collapsed;
                window.Accept.IsDefault = true;
                window.Accept.IsCancel = true;
            }

            bool accepted = window.ShowDialog() == true;
            if (!confirm)
            {
                return MessageBoxResult.OK;
            }
            return accepted ? MessageBoxResult.Yes : MessageBoxResult.No;
        }

        private void Accept_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }
    }
}
