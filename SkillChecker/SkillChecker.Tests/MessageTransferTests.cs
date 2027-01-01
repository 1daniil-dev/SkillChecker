using SkillChecker.Common.Protocol;

namespace SkillChecker.Tests
{
    public class MessageTransferTests
    {
        private static (TransferFrame Begin, TransferFrame[] Parts) Example()
        {
            var message = ProtocolMessage.Request(Commands.TestData, new string('я', 600_000));
            var raw = message.ToUtf8();
            var header = MessageTransfer.Describe(message, raw, new MessageBody(raw, raw.Length));
            return (header, MessageTransfer.Split(header, raw).ToArray());
        }

        [Fact]
        public void CompleteMessageRequiresEveryPartExactlyOnce()
        {
            var (header, parts) = Example();
            Assert.Equal(3, parts.Length);
            var transfer = new MessageTransfer(header);
            Assert.False(transfer.Append(parts[0]));
            Assert.Throws<ProtocolException>(() => transfer.Append(parts[0]));
            Assert.Throws<ProtocolException>(() => transfer.Append(parts[2]));
            Assert.Throws<ProtocolException>(() => transfer.Finish());
            Assert.False(transfer.Append(parts[1]));
            Assert.True(transfer.Append(parts[2]));
            Assert.Equal(new string('я', 600_000), transfer.Finish().Body<string>());
            Assert.Throws<ProtocolException>(() => transfer.Append(parts[2]));
        }

        [Fact]
        public void RejectsWrongOwnerSizeOrHash()
        {
            var (header, parts) = Example();
            var transfer = new MessageTransfer(header);
            Assert.Throws<ProtocolException>(() => transfer.Append(parts[0] with { Transfer = Guid.NewGuid() }));
            Assert.Throws<ProtocolException>(() => transfer.Append(parts[0] with { Request = Guid.NewGuid() }));
            Assert.Throws<ProtocolException>(() => transfer.Append(parts[0] with { Content = [1] }));
            parts[0].Content![1000] ^= 1;
            foreach (var part in parts) transfer.Append(part);
            var error = Assert.Throws<ProtocolException>(() => transfer.Finish());
            Assert.Contains("контрольная сумма", error.Message);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(7)]
        public void RejectsInvalidMetadata(int offset)
        {
            var (header, _) = Example();
            header.Content![offset] ^= 1;
            Assert.Throws<ProtocolException>(() => new MessageTransfer(header));
        }
    }
}
