using System.Windows;
using System.Windows.Controls;
using SkillChecker.Common.Protocol;
using SkillChecker.Data;
using SkillChecker.Teacher.Views;
using SkillChecker.ViewModels;
using SkillCheckerServer;
using ProtocolCommands = SkillChecker.Common.Protocol.Commands;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public class TeacherExitTests
    {
        private readonly WpfThread _wpf;
        public TeacherExitTests(WpfThread wpf) => _wpf = wpf;

        private static string Description(Window dialog) => Assert.IsType<TextBlock>(dialog.FindName("Description")).Text;

        private static int Count(Window dialog, string label)
        {
            var details = Assert.IsType<ItemsControl>(dialog.FindName("Details"));
            return details.Items.Cast<KeyValuePair<string, int>>().Single(pair => pair.Key == label).Value;
        }

        [Theory]
        [InlineData("Light", true)]
        [InlineData("Dark", false)]
        public Task EmptyWaitingRoomRequiresConfirmation(string theme, bool scheduled) => _wpf.RunAsync(() =>
        {
            using var palette = ExitDialog.UseTheme(theme);
            using var session = new StudentSession();
            var server = session.Server;
            server.OpenAccess(Array.Empty<string>());
            ExitDialog.Check(() => Assert.True(ServerExitDialog.Confirm(server.GetShutdownStatus)), false, null);
            DateTimeOffset? start = scheduled ? DateTimeOffset.Now.AddMinutes(10) : null;
            server.CreateRoom(new RunOptions(StudentSession.TestName, "ИС", 15, start));
            ExitDialog.Check(() => Assert.False(ServerExitDialog.Confirm(server.GetShutdownStatus)), false,
                "Закрыть сервер", dialog =>
                {
                    Assert.Contains(StudentSession.TestName, Description(dialog));
                    Assert.Contains(scheduled ? $"{start:HH:mm}" : "комната ожидания", Description(dialog));
                    Assert.Equal(0, Count(dialog, "Участников"));
                });
            Assert.Equal(start, server.GetRoom()!.Options.StartAt);
        });

        [Fact]
        public Task WarningTracksAccessUntilTheLastTestCloses() => _wpf.RunAsync(() =>
        {
            using var session = new StudentSession();
            var server = session.Server;
            server.Library.Save("История", server.Library.Read(StudentSession.TestName));
            server.OpenAccess(new[] { StudentSession.TestName, "История" });
            ExitDialog.Check(() => Assert.False(ServerExitDialog.Confirm(server.GetShutdownStatus)), null,
                "Закрыть сервер", dialog =>
                {
                    Assert.Equal(2, Count(dialog, "Открыто тестов"));
                    var details = Assert.IsType<ItemsControl>(dialog.FindName("Details"));
                    var items = (System.Collections.Specialized.INotifyCollectionChanged)details.Items;
                    items.CollectionChanged += (_, _) =>
                    {
                        if (details.Items.Count == 1 && Count(dialog, "Открыто тестов") == 1)
                            server.OpenAccess(Array.Empty<string>());
                    };
                    server.OpenAccess(new[] { StudentSession.TestName });
                });
        });

        [Fact]
        public Task ClosedAccessStillProtectsAnIndependentAttempt() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            var server = session.Server;
            server.OpenAccess(new[] { StudentSession.TestName });
            await session.StartAsync();
            server.OpenAccess(Array.Empty<string>());
            ExitDialog.Check(() => Assert.False(ServerExitDialog.Confirm(server.GetShutdownStatus)), false,
                "Закрыть сервер", dialog => Assert.Equal(1, Count(dialog, "Несданных самостоятельных работ")));
            session.Student.SubmitCommand.Execute(null);
            await session.UntilAsync(() => session.Student.AppState == AppState.Result && !session.Student.Busy);
            ExitDialog.Check(() => Assert.True(ServerExitDialog.Confirm(server.GetShutdownStatus)), false, null);
        });

        private static ProtocolClient Connect(Server server) =>
            new ProtocolClient("127.0.0.1", server.Port, server.CertificateFingerprint, server.Lesson.Code);

        private static async Task<Submission> StartWithOneSubmissionAsync(Server server,
            ProtocolClient first, ProtocolClient second)
        {
            server.CreateRoom(new RunOptions(StudentSession.TestName, "ИС", 15));
            foreach (var client in new[] { first, second })
            {
                var student = new StudentProgress(Guid.NewGuid(), client == first ? "Анна" : "Иван", "ИС");
                client.SetProgress(student);
                await client.RequestAsync<bool>(ProtocolMessage.Ping, student, ProtocolMessage.Ping);
                await client.RequestAsync<SessionReply>(RunState.Command, Guid.Empty, RunState.Command);
            }
            server.UpdateRoom((run, now) => run.Start(now));
            var id = server.GetRoom()!.State.Id;
            foreach (var client in new[] { first, second })
                await client.RequestAsync<TestContent>(ProtocolCommands.GetTest,
                    new SessionTest(id, StudentSession.TestName), ProtocolCommands.TestData);
            var work = new Submission("Анна", "ИС", StudentSession.TestName,
                new() { new() { 1 }, new() { 0, 2 }, new() }, new() { "", "", "Рим" }, id);
            await first.RequestAsync<SubmissionReceipt>(ProtocolCommands.SubmitOnce,
                new SubmissionAttempt(Guid.NewGuid(), work), ProtocolCommands.Result);
            return work;
        }

        [Fact]
        public Task CancellingExitLetsSecondStudentSubmit() => _wpf.RunAsync(async () =>
        {
            using var session = new StudentSession();
            var server = session.Server;
            using var first = Connect(server);
            using var second = Connect(server);
            var work = await StartWithOneSubmissionAsync(server, first, second);
            ExitDialog.Check(() => Assert.False(ServerExitDialog.Confirm(server.GetShutdownStatus)), false,
                "Закрыть сервер", dialog => Assert.Equal(1, Count(dialog, "Сдали работу")));
            await second.RequestAsync<SubmissionReceipt>(ProtocolCommands.SubmitOnce,
                new SubmissionAttempt(Guid.NewGuid(), work with { StudentName = "Иван" }), ProtocolCommands.Result);
            ExitDialog.Check(() => Assert.False(ServerExitDialog.Confirm(server.GetShutdownStatus)), null,
                "Закрыть сервер", dialog =>
                {
                    Assert.Equal(2, Count(dialog, "Сдали работу"));
                    Assert.Equal(0, Count(dialog, "Не сдали работу"));
                    server.UpdateRoom((run, now) => run.Finish(now));
                });
            Assert.All(server.GetRoom()!.Members, member => Assert.NotNull(member.Score));
        });

        [Theory]
        [InlineData("Dark", false)]
        [InlineData("Light", true)]
        public Task RunningRoomShowsActualCountsBeforeShutdown(string theme, bool finish) => _wpf.RunAsync(async () =>
        {
            using var palette = ExitDialog.UseTheme(theme);
            using var session = new StudentSession();
            var server = session.Server;
            using var first = Connect(server);
            using var second = Connect(server);
            var work = await StartWithOneSubmissionAsync(server, first, second);
            if (finish) server.UpdateRoom((run, now) => run.Finish(now));

            bool confirmed = false;
            ExitDialog.Check(() => confirmed = ServerExitDialog.Confirm(server.GetShutdownStatus), true,
                "Закрыть сервер", dialog =>
                {
                    Assert.Contains(finish ? "приём последних работ" : "проводится тестирование", Description(dialog));
                    Assert.Equal(2, Count(dialog, "Участников"));
                    Assert.Equal(1, Count(dialog, "Сдали работу"));
                    Assert.Equal(1, Count(dialog, "Не сдали работу"));
                    Assert.True(dialog.ActualHeight < 600);
                });
            Assert.True(confirmed);
            server.Stop();
            session.RestartWithoutCode(0);
            using var db = new StorageContext(session.Server.DbPath);
            Assert.Equal(work.RunId, Assert.Single(db.Results).RunId);
            Assert.Null(session.Server.GetRoom());
        });
    }
}
