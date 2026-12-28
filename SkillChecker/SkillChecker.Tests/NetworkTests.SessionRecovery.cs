using System.Net.Sockets;
using System.Runtime.CompilerServices;
using SkillChecker.Common.Protocol;

namespace SkillChecker.Tests
{
    public sealed partial class NetworkTests
    {
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_socket")]
        private static extern ref TcpClient? SocketOf(ProtocolClient client);

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_ticket")]
        private static extern ref SessionTicket? TicketOf(ProtocolClient client);

        private void RotateCode()
        {
            string? previous = _server.Lesson.Code;
            do
            {
                _server.Lesson.SetRequired(true);
            } while (_server.Lesson.Code == previous);
        }

        private static async Task InterruptAsync(ProtocolClient client)
        {
            var lost = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnStatus(string message)
            {
                if (message.Length > 0) lost.TrySetResult();
            }

            client.StatusChanged += OnStatus;
            try
            {
                SocketOf(client)!.Dispose();
                await lost.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }
            finally
            {
                client.StatusChanged -= OnStatus;
            }
        }

        [Theory]
        [InlineData(true, true)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public async Task RegisteredStudentKeepsSessionWhenEntryModeChanges(bool initialCode, bool nextCode)
        {
            _server.Lesson.SetRequired(initialCode);
            var original = _server.Lesson.Code;
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            using var client = Connect();
            await RegisterAsync(client, student);
            if (nextCode) RotateCode();
            else _server.Lesson.SetRequired(false);

            await InterruptAsync(client);
            await RegisterAsync(client, student);
            var row = Assert.Single(_server.Monitor.Snapshot());
            Assert.True(row.Connected);
            Assert.Equal(student, row.Progress);

            using var newcomer = new ProtocolClient("127.0.0.1", _server.Port, _server.CertificateFingerprint, original);
            var other = student with { SessionId = Guid.NewGuid() };
            if (initialCode && nextCode)
                await Assert.ThrowsAsync<ProtocolException>(() => RegisterAsync(newcomer, other));
            else
                await Assert.ThrowsAsync<ServerReplyException>(() => RegisterAsync(newcomer, other));
            Assert.Single(_server.Monitor.Snapshot());
        }

        [Fact]
        public async Task RecoveryIsBoundToRegisteredSessionAndSurvivesRepeatedDisconnects()
        {
            _server.Lesson.SetRequired(false);
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            var other = student with { SessionId = Guid.NewGuid() };
            using var first = Connect();
            using var second = Connect();
            await RegisterAsync(first, student);
            await RegisterAsync(second, other);
            var ticket = Assert.IsType<SessionTicket>(TicketOf(first));
            Assert.Equal(32, ticket.Token.Length);
            Assert.Equal(student.SessionId, ticket.SessionId);
            _server.Lesson.SetRequired(true);

            using var mismatched = new ProtocolClient("127.0.0.1", _server.Port, _server.CertificateFingerprint);
            TicketOf(mismatched) = ticket with { SessionId = other.SessionId };
            await Assert.ThrowsAsync<ServerReplyException>(() => RegisterAsync(mismatched, other));
            for (int i = 0; i < 2; i++)
            {
                await InterruptAsync(first);
                await RegisterAsync(first, student);
            }
            var rows = _server.Monitor.Snapshot();
            Assert.Equal(2, rows.Count);
            Assert.All(rows, row => Assert.True(row.Connected));
        }

        [Fact]
        public async Task RecoveredConnectionCannotRejoinRoomAfterExclusion()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            using var client = Connect();
            await RegisterAsync(client, student);
            await SessionAsync(client);
            _server.UpdateRoom((run, _) => run.Remove(student.SessionId));
            _server.Lesson.SetRequired(false);
            await InterruptAsync(client);
            var error = await Assert.ThrowsAsync<ServerReplyException>(() => SessionAsync(client));
            Assert.Contains("исключены", error.Message);
            Assert.Empty(_server.GetRoom()!.Members);
        }

        [Fact]
        public async Task CodeChangedWhileOfflinePreservesDeadlineAndClosedAdmission()
        {
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15, AllowLate: false));
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            using var client = Connect();
            await RegisterAsync(client, student);
            await SessionAsync(client);
            _server.UpdateRoom((run, now) => run.Start(now));
            var before = (await SessionAsync(client)).State!;
            await QuestionsAsync(client, before.Id);

            await InterruptAsync(client);
            RotateCode();
            var after = (await SessionAsync(client, before.Id)).State!;
            Assert.Equal(before.Id, after.Id);
            Assert.Equal(student.SessionId, Assert.Single(_server.GetRoom()!.Members).Id);
            var deadline = before.ServerTime.AddSeconds(before.SecondsLeft!.Value);
            var restored = after.ServerTime.AddSeconds(after.SecondsLeft!.Value);
            Assert.InRange((restored - deadline).TotalSeconds, -1, 1);
            Assert.Equal(100, (await SubmitAsync(client, CorrectWork(student, before.Id))).Score);
        }
    }
}
