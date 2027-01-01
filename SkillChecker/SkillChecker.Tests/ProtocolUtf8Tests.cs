using System.Text;
using System.Text.Json;
using SkillChecker.Common.Protocol;

namespace SkillChecker.Tests
{
    public class ProtocolUtf8Tests
    {
        [Fact]
        public void CyrillicIsWrittenDirectlyInNestedPayloads()
        {
            var name = "Ёж, Ў, І, е\u0308, «цитата», 你好, λ, 🍀, <a> & \"b\"\r\n";
            var message = ProtocolMessage.Request(Commands.TestsList, new[] { new TestListing(name, null, 30) });
            byte[] json = message.ToUtf8();
            Assert.Contains("Ёж, Ў, І", Encoding.UTF8.GetString(json));
            Assert.DoesNotContain("<a>", Encoding.UTF8.GetString(json));
            Assert.Equal(name, ProtocolMessage.FromUtf8(json).Body<TestListing[]>()[0].Name);
            var escaped = JsonSerializer.SerializeToUtf8Bytes(message, JsonSerializerOptions.Web);
            Assert.Equal(name, ProtocolMessage.FromUtf8(escaped).Body<TestListing[]>()[0].Name);
        }
    }
}
