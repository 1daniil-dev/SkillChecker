using SkillChecker.Common.Models;
using SkillChecker.Common.Protocol;

namespace SkillChecker.Tests
{
    public sealed partial class NetworkTests
    {
        [Fact]
        public void OversizedReviewCannotBePublishedEvenIfQuestionsFit()
        {
            var questions = _server.Library.Read(TestName);
            Assert.Null(TestTransferSize.Warning(TestName, questions));
            questions[2].AcceptableAnswers = [new string('я', 8_000_000)];
            const string large = "Длинный разбор";
            _server.Library.Save(large, questions, new TestSettings { Visible = false });
            var failure = Assert.Throws<InvalidOperationException>(() => _server.OpenAccess([TestName, large]));
            Assert.Contains("разбор работы", failure.Message);
            Assert.False(_server.Library.Settings()[large].Visible);
            Assert.Throws<InvalidOperationException>(() => _server.CreateRoom(new RunOptions(large, "ИС", 15)));
            _server.CreateRoom(new RunOptions(TestName, "ИС", 15));
        }

        [Fact]
        public void HighlyCompressibleTestStillExceedsUncompressedLimit()
        {
            var questions = _server.Library.Read(TestName);
            questions[0].Text = new string('я', 8_000_000);
            Assert.Contains("выдача вопросов", TestTransferSize.Warning(TestName, questions));
        }
    }
}
