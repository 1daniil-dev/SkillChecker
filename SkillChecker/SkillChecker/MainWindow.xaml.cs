using System.Windows;
using System.Windows.Input;
using SkillChecker.ViewModels;

namespace SkillChecker
{
    public partial class MainWindow : Window
    {
        private MainViewModel _viewModel;

        private void ToggleTheme(object sender, RoutedEventArgs e)
        {
            Desktop.Theme.Toggle();
        }

        public MainWindow()
        {
            InitializeComponent();
            _viewModel = new MainViewModel();
            DataContext = _viewModel;
            Loaded += async (_, _) => await _viewModel.SearchAsync();
            Closing += ConfirmClose;
            Closed += (_, _) => _viewModel.Close();
            KeyDown += MainWindow_KeyDown;
        }

        private async void ConfirmClose(object? sender, System.ComponentModel.CancelEventArgs args)
        {
            if (args.Cancel) return;
            args.Cancel = _viewModel.EndingAttempt || !_viewModel.ConfirmLeaving();
            if (args.Cancel || !_viewModel.HasIndependentAttempt) return;

            args.Cancel = true;
            IsEnabled = false;
            await _viewModel.EndIndependentAttemptAsync();
            // Повторный Close допустим только после завершения текущего события Closing.
            await Dispatcher.InvokeAsync(() =>
            {
                Closing -= ConfirmClose;
                Close();
            });
        }

        private void MainWindow_KeyDown(object? sender, KeyEventArgs e)
        {
            if (_viewModel.Busy) return;
            if (_viewModel.AppState == AppState.Testing)
            {
                if (e.Key == Key.Enter)
                {
                    _viewModel.NextQuestionCommand.Execute(null);
                    e.Handled = true;
                }
                else if (e.Key == Key.Escape)
                {
                    _viewModel.CancelTestCommand.Execute(null);
                    e.Handled = true;
                }
                else if (_viewModel.IsCurrentText)
                {
                    return;
                }
                else if (e.Key == Key.D1 || e.Key == Key.NumPad1)
                {
                    _viewModel.ToggleOptionCommand.Execute(0);
                    e.Handled = true;
                }
                else if (e.Key == Key.D2 || e.Key == Key.NumPad2)
                {
                    _viewModel.ToggleOptionCommand.Execute(1);
                    e.Handled = true;
                }
                else if (e.Key == Key.D3 || e.Key == Key.NumPad3)
                {
                    _viewModel.ToggleOptionCommand.Execute(2);
                    e.Handled = true;
                }
                else if (e.Key == Key.D4 || e.Key == Key.NumPad4)
                {
                    _viewModel.ToggleOptionCommand.Execute(3);
                    e.Handled = true;
                }
                else if (e.Key == Key.D5 || e.Key == Key.NumPad5)
                {
                    _viewModel.ToggleOptionCommand.Execute(4);
                    e.Handled = true;
                }
                else if (e.Key == Key.D6 || e.Key == Key.NumPad6)
                {
                    _viewModel.ToggleOptionCommand.Execute(5);
                    e.Handled = true;
                }
            }
            else if (_viewModel.AppState == AppState.Review)
            {
                if (e.Key == Key.Enter)
                {
                    _viewModel.SubmitCommand.Execute(null);
                    e.Handled = true;
                }
                else if (e.Key == Key.Escape)
                {
                    _viewModel.CancelTestCommand.Execute(null);
                    e.Handled = true;
                }
            }
            else if (_viewModel.AppState == AppState.Wait)
            {
                if (e.Key == Key.Enter && _viewModel.CanStartFromWait)
                {
                    _viewModel.StartFromWaitCommand.Execute(null);
                    e.Handled = true;
                }
            }
            else if (_viewModel.AppState == AppState.Result)
            {
                if (e.Key == Key.Enter)
                {
                    if (_viewModel.SubmissionPending) _viewModel.RetrySubmissionCommand.Execute(null);
                    else _viewModel.RestartCommand.Execute(null);
                    e.Handled = true;
                }
            }
        }

        private void ShowHotkeys_Click(object sender, RoutedEventArgs e)
        {
            string text = "Тестирование:\n" +
                "  Enter — следующий вопрос\n" +
                "  Esc — выйти из теста\n" +
                "  1-6 — выбрать вариант ответа\n\n" +
                "Проверка ответов:\n" +
                "  Enter — отправить результат\n" +
                "  Esc — выйти из теста\n\n" +
                "Ожидание теста:\n" +
                "  Enter — начать тест\n\n" +
                "Результат:\n" +
                "  Enter — начать заново";
            SkillChecker.Desktop.NoticeWindow.Present(text, "Горячие клавиши", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ShowAbout_Click(object sender, RoutedEventArgs e)
        {
            string text = "SkillChecker — Система тестирования учащихся\n\n" +
                "Клиент-серверная система для проведения тестов.\n" +
                "Преподаватель запускает сервер, студенты\n" +
                "подключаются через клиент и проходят тестирование.";
            SkillChecker.Desktop.NoticeWindow.Present(text, "О программе", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
