using SkillChecker.Common.Protocol;

namespace SkillChecker.Tests
{
    public class TransferFrameTests
    {
        private static readonly Guid Request = Guid.Parse("01020304-0506-0708-090a-0b0c0d0e0f10");

        [Fact]
        public void HeaderUsesNetworkOrder()
        {
            var frame = new TransferFrame(FrameKind.Data, Request, Guid.Empty, 2, [123, 125], "PING");
            var bytes = Convert.FromHexString("010102030405060708090A0B0C0D0E0F10" +
                "00000000000000000000000000000000" + "000000020450494E477B7D");
            Assert.Equal(bytes, frame.Encode());
            Assert.Equal(bytes, TransferFrame.Decode(bytes).Encode());
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(0, 99)]
        [InlineData(37, 255)]
        [InlineData(36, 1)]
        [InlineData(17, 1)]
        [InlineData(38, 255)]
        public void RejectsMalformedHeader(int offset, byte value)
        {
            var bytes = new TransferFrame(FrameKind.Data, Request, Guid.Empty, 2, [123, 125], "PING").Encode();
            bytes[offset] = value;
            Assert.Throws<ProtocolException>(() => TransferFrame.Decode(bytes));
        }

        [Fact]
        public async Task ShortReadsDoNotMergeAdjacentFrames()
        {
            using var stream = new ShortReads();
            var id = Guid.NewGuid();
            var ready = new TransferFrame(FrameKind.Ready, Request, id);
            var received = ready with { Kind = FrameKind.Received };
            foreach (var frame in new[] { ready, received })
                await ProtocolFramer.WriteBytesAsync(stream, frame.Encode(), default);
            stream.Position = 0;
            Assert.Equal(ready, TransferFrame.Decode(await ProtocolFramer.ReadBytesAsync(stream, default)));
            Assert.Equal(received, TransferFrame.Decode(await ProtocolFramer.ReadBytesAsync(stream, default)));
        }

        private sealed class ShortReads : MemoryStream
        {
            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
                => base.ReadAsync(buffer[..Math.Min(1, buffer.Length)], token);
        }
    }
}
