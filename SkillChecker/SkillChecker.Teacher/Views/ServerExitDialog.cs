using System.Windows;
using System.Windows.Threading;
using SkillChecker.Common.Protocol;
using SkillChecker.Desktop;
using SkillCheckerServer;

namespace SkillChecker.Teacher.Views
{
    public static class ServerExitDialog
    {
        public static bool Confirm(Func<ShutdownStatus?> getStatus)
        {
            var status = getStatus();
            if (status == null) return true;

            var dialog = NoticeWindow.CreateExit("Завершить работу SkillChecker?", "",
                "Закрыть сервер", "Продолжить работу");
            Update(dialog, status);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) =>
            {
                var current = getStatus();
                if (current == null)
                {
                    dialog.Close();
                    return;
                }
                if (current == status) return;
                status = current;
                Update(dialog, current);
            };
            timer.Start();
            try { return dialog.ShowDialog() == true; }
            finally { timer.Stop(); }
        }

        private static void Update(NoticeWindow dialog, ShutdownStatus status)
        {
            var details = new Dictionary<string, int>();
            if (status.Room is RunOptions room)
            {
                string name = $"«{room.Test}» · {room.Group}";
                dialog.Description.Text = status.Stage switch
                {
                    RunStage.Waiting when room.StartAt is DateTimeOffset start =>
                        $"Запланировано тестирование {name}\nНачало {start.LocalDateTime:dd.MM.yyyy в HH:mm}",
                    RunStage.Waiting => $"Открыта комната ожидания {name}",
                    RunStage.Finished => $"Идёт приём последних работ {name}",
                    _ => $"Сейчас проводится тестирование {name}"
                };
                details.Add("Участников", status.Participants);
                if (status.Stage != RunStage.Waiting)
                {
                    details.Add("Сдали работу", status.Submitted);
                    details.Add("Не сдали работу", status.Participants - status.Submitted);
                }
            }
            else
            {
                dialog.Description.Text = status.OpenTests > 0
                    ? "Открыт доступ для самостоятельного прохождения."
                    : "Доступ закрыт, но начатые работы ещё можно сдать.";
            }
            if (status.OpenTests > 0) details.Add("Открыто тестов", status.OpenTests);
            if (status.IndependentAttempts > 0) details.Add("Несданных самостоятельных работ", status.IndependentAttempts);
            dialog.Details.ItemsSource = details;
            dialog.Consequence.Visibility = Visibility.Visible;
            bool unsent = status.IndependentAttempts > 0 ||
                (status.Stage != RunStage.Waiting && status.Participants > status.Submitted);
            string consequence = unsent ? "Несданные работы могут быть потеряны."
                : status.Stage == RunStage.Waiting ? "Тестирование не начнётся." : "Доступ к тестированию закроется.";
            dialog.Consequence.Text = "При закрытии приложения сервер остановится.\n" + consequence;
        }
    }
}
