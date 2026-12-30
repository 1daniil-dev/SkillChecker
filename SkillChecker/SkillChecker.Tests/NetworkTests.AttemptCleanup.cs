using System.Runtime.CompilerServices;
using SkillChecker.Common.Protocol;
using SkillCheckerServer;

namespace SkillChecker.Tests
{
    public sealed partial class NetworkTests
    {
        // Передаём время очередной проверки, чтобы не ждать истечения двухчасового окна.
        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "RemoveExpiredAttempts")]
        private static extern void Cleanup(Server server, DateTimeOffset now, long timestamp);

        [Fact]
        public async Task CleanupAfterDeliveryGraceDoesNotRequireCatalogRequest()
        {
            _server.SaveTestSettings(TestName, null, 1, true);
            _server.OpenAccess(new[] { TestName });
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await RegisterAsync(client, student);
            var start = DateTimeOffset.UtcNow;
            var content = await IndependentAsync(client);
            _server.OpenAccess(Array.Empty<string>());
            Cleanup(_server, start.AddSeconds(70), Environment.TickCount64);
            Assert.Equal(1, _server.GetShutdownStatus()!.IndependentAttempts);
            Cleanup(_server, DateTimeOffset.UtcNow.AddSeconds(71), Environment.TickCount64);
            Assert.Null(_server.GetShutdownStatus());
            var work = CorrectWork(student, null) with { AttemptId = content.AttemptId };
            await Assert.ThrowsAsync<ServerReplyException>(() => SubmitAsync(client, work));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1440)]
        public async Task DisconnectedAttemptsExpireWithSession(int minutes)
        {
            _server.SaveTestSettings(TestName, null, minutes, true);
            _server.OpenAccess(new[] { TestName });
            using (var client = Connect())
            {
                await RegisterAsync(client, new StudentProgress(Guid.NewGuid(), "Анна", "ИС"));
                await IndependentAsync(client);
            }
            _server.OpenAccess(Array.Empty<string>());
            var now = DateTimeOffset.UtcNow;
            Cleanup(_server, now.AddMinutes(119), Environment.TickCount64 + 119 * 60000);
            Assert.Equal(1, _server.GetShutdownStatus()!.IndependentAttempts);
            Cleanup(_server, now.AddHours(2), Environment.TickCount64 + 120 * 60000);
            Assert.Null(_server.GetShutdownStatus());
        }

        [Fact]
        public async Task UnlimitedWorkSurvivesDisconnectAndCodeRotation()
        {
            _server.OpenAccess(new[] { TestName });
            using var client = Connect();
            var student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");
            await RegisterAsync(client, student);
            var original = await IndependentAsync(client);
            Assert.Null(original.SecondsLeft);
            Cleanup(_server, DateTimeOffset.UtcNow.AddDays(1), Environment.TickCount64);
            RotateCode();
            await InterruptAsync(client);
            await RegisterAsync(client, student);
            var restored = await IndependentAsync(client);
            Assert.NotNull(restored.AttemptId);
            Assert.Equal(original.AttemptId, restored.AttemptId);
            _server.OpenAccess(Array.Empty<string>());
            var work = CorrectWork(student, null) with { AttemptId = restored.AttemptId };
            Assert.Equal(100, (await SubmitAsync(client, work)).Score);
            Assert.Null(_server.GetShutdownStatus());
        }

        [Fact]
        public async Task ConcurrentAbandonmentsOnlyReleaseTheirOwnAttempts()
        {
            _server.OpenAccess(new[] { TestName });
            var clients = Enumerable.Range(0, 12).Select(_ => Connect()).ToArray();
            try
            {
                var ids = await Task.WhenAll(clients.Select(async client =>
                {
                    await RegisterAsync(client, new StudentProgress(Guid.NewGuid(), "Анна", "ИС"));
                    return (await IndependentAsync(client)).AttemptId!.Value;
                }));
                Assert.Equal(clients.Length, ids.Distinct().Count());
                _server.OpenAccess(Array.Empty<string>());
                await Task.WhenAll(Enumerable.Range(0, 6).Select(i => AbandonAsync(clients[i], ids[i])));
                Assert.Equal(6, _server.GetShutdownStatus()!.IndependentAttempts);
                foreach (int i in Enumerable.Range(6, 6))
                    Assert.Equal(ids[i], (await IndependentAsync(clients[i])).AttemptId);
            }
            finally
            {
                foreach (var client in clients) client.Dispose();
            }
        }
    }
}
