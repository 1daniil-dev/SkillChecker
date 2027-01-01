using SkillChecker.Common.Protocol;

namespace SkillChecker.Tests
{
    public sealed class AnswerSizeTests
    {
        [Theory]
        [InlineData("")]
        [InlineData("Кавычки \" & + < > \r\n\\ 😀")]
        public void TextBytesMatchesActualJson(string suffix)
        {
            var text = new string('я', 8191) + "😀" + suffix;
            int Length(string answer) => ProtocolMessage.Request(Commands.SubmitOnce, new[] { answer }).ToUtf8().Length;
            Assert.Equal(Length(text) - Length(""), ProtocolMessage.TextBytes(text));
        }
    }
}
