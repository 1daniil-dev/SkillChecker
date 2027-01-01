using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using SkillChecker.Common.Protocol;

namespace SkillChecker.Tests
{
    public class ProtocolChannelTests
    {
        [Fact]
        public async Task LargeRequestAndReplyUseBothAcknowledgments()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var token = timeout.Token;
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            using var student = new TcpClient();
            await student.ConnectAsync((IPEndPoint)listener.LocalEndpoint, token);
            using var teacher = await listener.AcceptTcpClientAsync(token);
            var client = new ProtocolChannel(student.GetStream(), false);
            var server = new ProtocolChannel(teacher.GetStream(), true);
            var text = Convert.ToBase64String(RandomNumberGenerator.GetBytes(1_200_000));
            var request = ProtocolMessage.Request(Commands.SubmitOnce, text);
            var response = client.ReadAsync(token);
            var sending = client.SendAsync(request, token);
            var received = await server.ReadAsync(token);
            Assert.Equal(text, received.Body<string>());
            await sending;
            await server.SendAsync(received.Reply(Commands.TestData, text), token);
            Assert.Equal(text, (await response).Response<string>(request, Commands.TestData));
        }

        [Fact]
        public async Task TruncatedTransferCannotReachApplication()
        {
            using var stream = new MemoryStream();
            var raw = new byte[1_100_000];
            var message = ProtocolMessage.Request(Commands.TestData, true);
            var first = MessageTransfer.Describe(message, raw, new MessageBody(raw, raw.Length));
            await ProtocolFramer.WriteBytesAsync(stream, first.Encode(), default);
            stream.Position = 0;
            var channel = new ProtocolChannel(stream, false);
            await Assert.ThrowsAsync<EndOfStreamException>(() => channel.ReadAsync(default));
        }

        [Fact]
        public async Task UnsolicitedReceiptIsRejected()
        {
            using var stream = new MemoryStream();
            var ack = new TransferFrame(FrameKind.Received, Guid.NewGuid(), Guid.NewGuid());
            await ProtocolFramer.WriteBytesAsync(stream, ack.Encode(), default);
            stream.Position = 0;
            await Assert.ThrowsAsync<ProtocolException>(() => new ProtocolChannel(stream, false).ReadAsync(default));
        }
    }
}
