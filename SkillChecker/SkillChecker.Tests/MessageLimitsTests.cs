using SkillChecker.Common.Protocol;

namespace SkillChecker.Tests
{
    public class MessageLimitsTests
    {
        [Theory]
        [InlineData(Commands.TestData, 16_000_000)]
        [InlineData(Commands.SubmitOnce, 16_000_000)]
        [InlineData(ProtocolMessage.Hello, 64_000)]
        [InlineData(ProtocolMessage.Ping, 64_000)]
        [InlineData("UNKNOWN", 64_000)]
        public void CommandLimitsIncludeBothEndpoints(string type, int max)
        {
            MessageLimits.Check(type, 1);
            MessageLimits.Check(type, max - 1);
            MessageLimits.Check(type, max);
            Assert.Throws<ProtocolException>(() => MessageLimits.Check(type, max + 1));
            Assert.Throws<ProtocolException>(() => MessageLimits.Check(type, 0));
        }

        [Theory]
        [InlineData(499_999, 1)]
        [InlineData(500_000, 1)]
        [InlineData(500_001, 2)]
        [InlineData(16_000_000, 32)]
        public void CountsLastPartExactlyOnce(int size, int count)
        {
            Assert.Equal(count, MessageLimits.Parts(size));
            Assert.Throws<ProtocolException>(() => MessageLimits.Parts(int.MaxValue));
        }

        [Fact]
        public void SizeIncludesEnvelopeAndEscapedCharacters()
        {
            var a = ProtocolMessage.Request(Commands.TestData, "");
            var b = a.Reply(a.Type, "я\n");
            Assert.Equal(a.ToUtf8().Length + 4, b.ToUtf8().Length);
        }
    }
}
