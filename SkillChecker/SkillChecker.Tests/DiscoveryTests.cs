using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using SkillChecker.Common.Protocol;
using Xunit;

namespace SkillChecker.Tests
{
    public class DiscoveryTests
    {
        private static UdpClient Listener() => new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        private static IPEndPoint Address(UdpClient socket) => (IPEndPoint)socket.Client.LocalEndPoint!;

        [Fact]
        public async Task FindsTwoServersWithoutDuplicates()
        {
            using var first = Listener();
            using var second = Listener();
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            var a = ServerDiscovery.RespondAsync(first, 9000, "Room-1", stop.Token);
            var b = ServerDiscovery.RespondAsync(second, 9020, "Room-2", stop.Token);
            var found = await ServerDiscovery.FindAsync(new[] { Address(first), Address(second), Address(first) }, stop.Token);
            stop.Cancel();
            try { await Task.WhenAll(a, b); }
            catch (OperationCanceledException) { }
            Assert.Equal(2, found.Count);
            Assert.Equal("Room-1", found[0].Name);
            Assert.Equal("127.0.0.1", found[0].Host);
            Assert.Equal(9020, found[1].Port);
        }

        [Fact]
        public async Task IgnoresMalformedAndUnrelatedReplies()
        {
            using var socket = Listener();
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            var find = ServerDiscovery.FindAsync(new[] { Address(socket) }, stop.Token);
            var request = await socket.ReceiveAsync(stop.Token);
            var query = new { Service = "SkillChecker", Version = ProtocolMessage.CurrentVersion, Nonce = Guid.NewGuid() };
            var reply = new { Query = query, Name = "Room", Id = Guid.NewGuid(), Port = 9000 };
            await socket.SendAsync(new byte[] { 0 }, request.RemoteEndPoint, stop.Token);
            await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(reply), request.RemoteEndPoint, stop.Token);
            Assert.Empty(await find);
        }

        [Fact]
        public async Task SearchCanBeCancelled()
        {
            using var socket = Listener();
            using var stop = new CancellationTokenSource();
            var find = ServerDiscovery.FindAsync(new[] { Address(socket) }, stop.Token);
            stop.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => find);
        }
    }
}
