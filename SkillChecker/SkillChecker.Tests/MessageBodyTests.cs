using System.Security.Cryptography;
using SkillChecker.Common.Protocol;

namespace SkillChecker.Tests
{
    public class MessageBodyTests
    {
        [Theory]
        [InlineData(4095, false)]
        [InlineData(4096, true)]
        [InlineData(4097, true)]
        public void CompressionDependsOnSizeAndContent(int length, bool compressed)
        {
            var data = ProtocolMessage.Request(Commands.TestData, true);
            var raw = new byte[length];
            var body = MessageBody.Prepare(data, raw);
            Assert.Equal(compressed, body.Compressed);
            Assert.Equal(raw, body.Decode(data.Type));
            Assert.False(MessageBody.Prepare(data, RandomNumberGenerator.GetBytes(length)).Compressed);
        }

        [Fact]
        public void AuthenticationAndTicketsAreNeverCompressed()
        {
            var data = ProtocolMessage.Request(ProtocolMessage.Hello, true);
            var raw = new byte[5000];
            Assert.False(MessageBody.Prepare(data, raw).Compressed);
            Assert.False(MessageBody.Prepare(data with
            {
                Type = Commands.TestData, Ticket = new SessionTicket(Guid.NewGuid(), new byte[32])
            }, raw).Compressed);
        }

        [Fact]
        public void DecoderRequiresExactInputAndOutputLengths()
        {
            var data = ProtocolMessage.Request(Commands.TestData, true);
            var encoded = MessageBody.Prepare(data, new byte[5000]).Bytes;
            foreach (var size in new[] { 4999, 5001, int.MaxValue })
                Assert.Throws<ProtocolException>(() => new MessageBody(encoded, size).Decode(data.Type));
            Assert.Throws<ProtocolException>(() => new MessageBody(encoded[..^1], 5000).Decode(data.Type));
            Assert.Throws<ProtocolException>(() => new MessageBody([.. encoded, 0], 5000).Decode(data.Type));
            Assert.Throws<ProtocolException>(() => new MessageBody(encoded, 5000).Decode(ProtocolMessage.Ping));
        }
    }
}
