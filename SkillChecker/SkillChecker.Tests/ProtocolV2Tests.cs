using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using SkillChecker.Common.Protocol;

namespace SkillChecker.Tests
{
    public class ProtocolV2Tests
    {
        [Fact]
        public void ResponsesRequireMatchingVersionTypeAndId()
        {
            var request = ProtocolMessage.Request(Commands.GetTest, "Тест");
            var reply = request.Reply(Commands.TestData, true);
            Assert.Throws<ProtocolException>(() => (reply with { Version = 1 }).Response<bool>(request, Commands.TestData));
            Assert.Throws<ProtocolException>(() => (reply with { RequestId = Guid.NewGuid() }).Response<bool>(request, Commands.TestData));
            Assert.Throws<ProtocolException>(() => reply.Response<bool>(request, "UNKNOWN"));
            Assert.Throws<ServerReplyException>(() => request.Error("Нет теста").Response<bool>(request, Commands.TestData));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task TlsOnlyAcceptsPinnedCertificate(bool trusted)
        {
            using var certificate = SecureChannel.CreateCertificate();
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            CancellationToken token = timeout.Token;
            using var client = new ProtocolClient("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port,
                trusted ? SecureChannel.Fingerprint(certificate) : "untrusted");
            string text = "Текст | с разделителями, ; и переносом\nстроки";
            Task<string> response = client.RequestAsync<string>("Echo", text, "Echo");
            using var peer = await listener.AcceptTcpClientAsync(token);
            using var stream = new SslStream(peer.GetStream());
            try
            {
                await stream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, token);
                if (trusted)
                {
                    for (int i = 0; i < 2; i++)
                    {
                        var message = await ProtocolMessage.ReadAsync(stream, token);
                        await message.SendAsync(stream, token);
                    }
                    Assert.Equal(text, await response);
                }
            }
            catch (Exception ex) when (!trusted && (ex is AuthenticationException || ex is IOException))
            {
            }
            if (!trusted)
            {
                var error = await Assert.ThrowsAsync<CertificateMismatchException>(() => response);
                Assert.Equal(SecureChannel.Fingerprint(certificate), error.Fingerprint);
            }
        }
    }
}
