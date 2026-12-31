using System.Windows;

namespace SkillChecker.Desktop
{
    internal partial class NoticeWindow : Window
    {
        private NoticeWindow()
        {
            InitializeComponent();
        }

        public static NoticeWindow CreateExit(string title, string message, string action, string cancel)
        {
            var window = Create(message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning);
            window.Cancel.Content = cancel;
            window.Cancel.SetResourceReference(StyleProperty, "ActionButton");
            window.Accept.Content = action;
            window.Accept.SetResourceReference(StyleProperty, "DangerButton");
            window.Accept.FontSize = window.Cancel.FontSize;
            window.Accept.Padding = window.Cancel.Padding;
            return window;
        }

        public static bool RetrySave(string message)
        {
            var window = Create(message, "Не удалось сохранить файл", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            window.Accept.Content = "Повторить сохранение";
            window.Cancel.Content = "Отмена";
            return window.ShowDialog() == true;
        }

        private static NoticeWindow Create(string message, string title, MessageBoxButton buttons, MessageBoxImage image)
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

            return window;
        }

        public static MessageBoxResult Present(string message, string title, MessageBoxButton buttons, MessageBoxImage image)
        {
            var window = Create(message, title, buttons, image);
            bool accepted = window.ShowDialog() == true;
            if (buttons != MessageBoxButton.YesNo)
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
