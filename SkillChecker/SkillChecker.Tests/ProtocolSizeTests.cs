using SkillChecker.Common.Models;
using SkillChecker.Common.Protocol;

namespace SkillChecker.Tests
{
    public class ProtocolSizeTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task SmallQuestionsCanHaveReviewLargerThanOneFrame(bool deferred)
        {
            var questions = Enumerable.Range(1, 100).Select(i => new Question
            {
                Text = $"Вопрос {i}",
                Type = QuestionTypes.Text,
                AcceptableAnswers = Enumerable.Range(1, 20).Select(j => new string('я', 300) + $"-{i}-{j}").ToList()
            }).ToList();
            TestDocument.ValidateQuestions(questions);
            var views = questions.ConvertAll(q => new QuestionView { Text = q.Text, Type = q.Type });
            var data = ProtocolMessage.Request(Commands.TestData, new TestContent(views, null, 30));
            using var stream = new MemoryStream();
            await data.SendAsync(stream, default);
            Assert.InRange(stream.Length, 1, 20000);

            var grade = new Grade(0, 0, questions.ConvertAll(q => new GradedAnswer(false, [], q.AcceptableAnswers)));
            var review = deferred
                ? data.Reply(RunState.Command, new { State = (RunState?)null, Review = grade })
                : data.Reply(Commands.Result, grade);
            await Assert.ThrowsAsync<ProtocolException>(() => review.SendAsync(Stream.Null, default));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(0)]
        [InlineData(1)]
        public async Task FrameLimitCountsUtf8BytesWithoutLengthPrefix(int delta)
        {
            int length = ProtocolFramer.MaxFrameSize + delta;
            string text = new string('я', length / 2) + (length % 2 == 0 ? "" : "a");
            using var stream = new MemoryStream();
            if (delta > 0)
            {
                await Assert.ThrowsAsync<ProtocolException>(() => ProtocolFramer.WriteFrameAsync(stream, text));
                Assert.Equal(0, stream.Length);
                return;
            }
            await ProtocolFramer.WriteFrameAsync(stream, text);
            Assert.Equal(length + ProtocolFramer.HeaderSize, stream.Length);
            stream.Position = 0;
            Assert.Equal(text, await ProtocolFramer.ReadFrameAsync(stream));
        }
    }
}
