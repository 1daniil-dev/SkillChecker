using System.Windows;
using System.Windows.Controls;
using SkillChecker.Common.Protocol;
using SkillChecker.Teacher.ViewModels;
using SkillChecker.Teacher.Views;
using SkillChecker.Desktop;
using SkillChecker.Teacher.Models;
using SkillChecker.Teacher.Services;
using System.IO;

namespace SkillChecker.Teacher
{
    public partial class MainWindow
    {
        private static bool Confirm(string text) => NoticeWindow.Present(text, "SkillChecker",
            MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

        private static void TryRoom(Action action)
        {
            try { action(); }
            catch (Exception ex) { NoticeWindow.Present(ex.Message, "SkillChecker", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void ServerInfo(object sender, RoutedEventArgs e)
        {
            var popup = new ContextMenu { DataContext = _viewModel };
            var address = new MenuItem { Command = _viewModel.CopyAddressCommand, StaysOpenOnClick = true };
            var caption = new StackPanel();
            caption.Children.Add(new TextBlock { Text = _viewModel.IpAddressText });
            var feedback = new TextBlock();
            feedback.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(TeacherViewModel.AddressLabel)) { Source = _viewModel });
            caption.Children.Add(feedback);
            address.Header = caption;
            popup.Items.Add(address);
            var code = new MenuItem { Command = _viewModel.CopyLessonCodeCommand, StaysOpenOnClick = true };
            code.SetBinding(HeaderedItemsControl.HeaderProperty, new System.Windows.Data.Binding(nameof(TeacherViewModel.LessonLabel)) { Source = _viewModel });
            popup.Items.Add(code);
            var toggle = new MenuItem { Header = _viewModel.LessonAction };
            toggle.Click += ToggleLessonCode;
            popup.Items.Add(toggle);
            popup.PlacementTarget = (Button)sender;
            popup.IsOpen = true;
        }

        private void ExpandCode(object sender, RoutedEventArgs e)
        {
            var window = new Window
            {
                Owner = this, Title = "Код подключения", WindowStyle = WindowStyle.None,
                WindowState = WindowState.Maximized, ResizeMode = ResizeMode.NoResize, DataContext = _viewModel
            };
            window.SetResourceReference(BackgroundProperty, "Canvas");
            var panel = new DockPanel { Margin = new Thickness(50) };
            var close = new Button { Content = "Закрыть   Esc", HorizontalAlignment = HorizontalAlignment.Right, IsCancel = true };
            DockPanel.SetDock(close, Dock.Top);
            panel.Children.Add(close);
            var number = new Button { Command = _viewModel.CopyLessonCodeCommand, FontSize = 100, FontWeight = FontWeights.SemiBold,
                BorderThickness = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent };
            number.SetResourceReference(ForegroundProperty, "AccentText");
            number.SetBinding(ContentControl.ContentProperty, nameof(TeacherViewModel.RoomCode));
            panel.Children.Add(new Viewbox { Child = number });
            window.Content = panel;
            void CloseOnStart(object? source, System.ComponentModel.PropertyChangedEventArgs args)
            {
                if (args.PropertyName == nameof(TeacherViewModel.WaitingVisible) && _viewModel.WaitingVisible != Visibility.Visible)
                    window.Close();
            }
            _viewModel.PropertyChanged += CloseOnStart;
            try { window.ShowDialog(); }
            finally { _viewModel.PropertyChanged -= CloseOnStart; }
        }

        private void NewRun(object sender, RoutedEventArgs e) => Configure(null);
        private void RepeatRoom(object sender, RoutedEventArgs e) => Configure(_viewModel.RepeatOptions);
        private void Configure(RunOptions? previous)
        {
            if (!_viewModel.Tests.Any(t => t.QuestionCount > 0))
            {
                NavList.SelectedItem = TestsTab;
                NoticeWindow.Present("Сначала создайте или импортируйте тест.", "SkillChecker", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            ShowSetup(previous, false);
        }

        private void CloseEditor()
        {
            SessionEditor.Content = null;
            UpdatePanels();
        }

        private void ShowSetup(RunOptions? previous, bool editing)
        {
            FilterAll.IsChecked = true;
            var form = new RunView(_viewModel.Tests, previous, editing);
            form.Cancelled += CloseEditor;
            form.PreviewRequested += OpenPreview;
            form.Saved += options => TryRoom(() =>
            {
                if (editing)
                    _viewModel.ChangeRoom((run, now) => run.Schedule(options.StartAt, now));
                else
                {
                    if (previous != null) _viewModel.OpenHistory(null);
                    _viewModel.CreateRoom(options);
                }
                CloseEditor();
            });
            SessionEditor.Content = form;
            UpdatePanels();
        }

        private void EditTime(object sender, RoutedEventArgs e) => ShowSetup(_viewModel.Room!.Options, true);

        private void StudentPreview(object sender, RoutedEventArgs e)
        {
            var preview = new Window
            {
                Title = "Вид учащегося", Owner = this, Width = 770, Height = 595,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new ContentControl { Content = _viewModel, ContentTemplate = (DataTemplate)FindResource("WaitingCard"),
                    VerticalAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Stretch }
            };
            preview.SetResourceReference(BackgroundProperty, "Canvas");
            preview.SetResourceReference(ForegroundProperty, "Ink");
            void CheckStart(object? source, System.ComponentModel.PropertyChangedEventArgs args)
            {
                if (args.PropertyName == nameof(TeacherViewModel.WaitingVisible) && _viewModel.WaitingVisible != Visibility.Visible)
                    preview.Close();
            }
            _viewModel.PropertyChanged += CheckStart;
            try { preview.ShowDialog(); }
            finally { _viewModel.PropertyChanged -= CheckStart; }
        }

        private void ParticipantFilter(object sender, RoutedEventArgs e)
        {
            if (_viewModel != null && sender is RadioButton button && int.TryParse(button.Tag?.ToString(), out int filter))
                _viewModel.FilterParticipants(filter);
        }

        private void ShowParameters(object sender, RoutedEventArgs e)
        {
            if (_viewModel.Room is not { Options: var options }) return;
            var rules = new[]
            {
                options.Test + " · " + options.Group,
                $"Длительность — {options.Minutes} мин",
                options.AllowLate ? "Вход после начала разрешён" : "Вход после начала закрыт",
                options.Individual ? "Индивидуальный отсчёт времени" : "Общий отсчёт времени",
                options.ImmediateReview ? "Разбор сразу после сдачи" : "Разбор после завершения для всех"
            };
            NoticeWindow.Present(string.Join(Environment.NewLine, rules), "Параметры тестирования", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void StartRoom(object sender, RoutedEventArgs e)
        {
            FilterAll.IsChecked = true;
            if (!_viewModel.CanStart) return;
            int lost = _viewModel.Participants.Count - _viewModel.OnlineCount;
            string message = lost == 0 ? "Начать тестирование сейчас для всех участников?" :
                $"Потеряли связь — {lost}. Сейчас подключено — {_viewModel.OnlineCount}. Начать тестирование?";
            if (Confirm(message))
                TryRoom(() => _viewModel.StartRoom(lost));
        }

        private void FinishRoom(object sender, RoutedEventArgs e)
        {
            if (Confirm("Завершить тестирование? Подключённые учащиеся отправят ответы автоматически. Работы без связи могут не поступить."))
                TryRoom(() => _viewModel.ChangeRoom((run, now) => run.Finish(now)));
        }

        private void AddTime(object sender, RoutedEventArgs e)
        {
            var menu = new ContextMenu { PlacementTarget = (Button)sender };
            foreach (int minutes in new[] { 5, 10, 15 })
            {
                var item = new MenuItem { Header = $"+{minutes} мин" };
                item.Click += (_, _) => TryRoom(() => _viewModel.ChangeRoom((run, now) => run.Extend(minutes, now)));
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }

        private void CancelRoom(object sender, RoutedEventArgs e)
        {
            if (Confirm("Отменить тестирование и закрыть комнату ожидания?")) BackHome(sender, e);
        }

        private void RemoveMember(object sender, RoutedEventArgs e)
        {
            if (((Button)sender).DataContext is Participant member && Confirm("Исключить участника " + member.Name + "?"))
                TryRoom(() => _viewModel.ChangeRoom((run, _) => run.Remove(member.Id)));
        }

        private void BackHome(object sender, RoutedEventArgs e) => TryRoom(() => _viewModel.OpenHistory(null));

        private void FitHome(object sender, SizeChangedEventArgs e)
        {
            double space = Math.Clamp((e.NewSize.Height - 592) / 100, 0, 1);
            QuickActions.Margin = new Thickness(0, 43 * space, 0, 18 + 36 * space);
        }

        private void ToggleHistory(object sender, RoutedEventArgs e) => _viewModel.ToggleHistory();

        private void HistoryClick(object sender, RoutedEventArgs e)
        {
            if (((Button)sender).DataContext is RunReport item) _viewModel.OpenHistory(item.Id);
        }

        private void OpenAnswers(object sender, RoutedEventArgs e)
        {
            if (((Button)sender).DataContext is Participant member && member.SubmissionId != null)
                _viewModel.SelectedResult = _viewModel.Results.FirstOrDefault(row => row.SubmissionId == member.SubmissionId);
        }

        private void DeleteRun(object sender, RoutedEventArgs e)
        {
            if (_viewModel.Report is not RunReport report) return;
            int count = _viewModel.Results.Count(row => row.RunId == report.Id);
            if (Confirm($"Удалить запуск «{report.Test}» для группы {report.Group} от {report.Date}?\n\n" +
                $"Будут удалены ведомость и работы этого запуска ({count}). Тест останется в библиотеке. Действие необратимо."))
                TryRoom(() => _viewModel.DeleteReport(report.Id, count));
        }

        private void ExportRoom(object sender, RoutedEventArgs e) =>
            TryRoom(() =>
            {
                var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = "results.xlsx" };
                if (dialog.ShowDialog(this) != true || _viewModel.Report is not RunReport report) return;
                File.WriteAllBytes(dialog.FileName, ExcelExportService.BuildRun(report));
                NoticeWindow.Present("Ведомость сохранена", "SkillChecker", MessageBoxButton.OK, MessageBoxImage.Information);
            });

        private void SelectAccess(object sender, RoutedEventArgs e)
        {
            var form = new AccessView(_viewModel.Tests, _viewModel.Allowed);
            form.Cancelled += CloseEditor;
            form.Saved += names => TryRoom(() =>
            {
                _viewModel.SetAccess(names);
                CloseEditor();
            });
            SessionEditor.Content = form;
            UpdatePanels();
        }

        private void PreviewAccess(object sender, RoutedEventArgs e)
        {
            AccessView.ShowCatalog(this, _viewModel.OpenTests);
        }

        private void StopAccess(object sender, RoutedEventArgs e)
        {
            if (Confirm("Закрыть доступ? Начатые работы можно будет сдать."))
                TryRoom(() => _viewModel.SetAccess(new List<string>()));
        }
    }
}
