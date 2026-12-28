using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SkillChecker.Desktop.Tests
{
    internal static class ExitDialog
    {
        public static IDisposable UseTheme(string theme) => new Palette(theme);

        private sealed class Palette : IDisposable
        {
            private readonly ResourceDictionary _previous;
            private readonly IList<ResourceDictionary> _resources = Application.Current.Resources.MergedDictionaries;

            public Palette(string theme)
            {
                _previous = _resources[0];
                _resources[0] = new ResourceDictionary
                {
                    Source = new Uri($"/SkillChecker.Teacher;component/Desktop/{theme}.xaml", UriKind.Relative)
                };
            }

            public void Dispose() => _resources[0] = _previous;
        }

        // null вместо выбора ожидает автоматического закрытия окна при смене состояния.
        public static void Check(Action request, bool? accept, string? action, Action<Window>? inspect = null)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            int count = 0;
            Window? previous = null;
            Exception? error = null;
            long started = Environment.TickCount64;
            timer.Tick += (_, _) =>
            {
                var dialog = Application.Current.Windows.OfType<Window>()
                    .FirstOrDefault(w => w.IsVisible && w.GetType().Name == "NoticeWindow");
                if (dialog == null) return;
                if (previous == dialog)
                {
                    if (Environment.TickCount64 - started < 5000) return;
                    error = new TimeoutException("Предупреждение осталось открытым.");
                    dialog.Close();
                    return;
                }
                previous = dialog;
                count++;
                error ??= Record.Exception(() =>
                {
                    var stay = Assert.IsType<Button>(dialog.FindName("Cancel"));
                    var leave = Assert.IsType<Button>(dialog.FindName("Accept"));
                    Assert.True(stay.IsDefault);
                    Assert.True(stay.IsCancel);
                    Assert.Equal(action, leave.Content);
                    Assert.Same(dialog.FindResource("Bad"), leave.Foreground);
                    Assert.True(leave.TranslatePoint(new Point(leave.ActualWidth, 0), dialog).X <= dialog.ActualWidth);
                    inspect?.Invoke(dialog);
                    if (accept == true) leave.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    else if (accept == false) dialog.Close();
                });
                if (error != null && dialog.IsVisible) dialog.Close();
            };
            timer.Start();
            try { request(); }
            finally { timer.Stop(); }
            Assert.Null(error);
            Assert.Equal(action == null ? 0 : 1, count);
        }
    }
}
