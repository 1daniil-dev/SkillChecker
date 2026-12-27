using System.Text.Json;
using SkillChecker.Common.Models;

namespace SkillChecker.Tests
{
    public class TestDocumentTests
    {
        private const string Questions = """[{"Text":"2 + 2","Options":["3","4"],"CorrectAnswerIndex":1}]""";

        [Fact]
        public void ImportsArrayAndDocumentWithDefaults()
        {
            var legacy = TestDocument.Parse(Questions);
            Assert.Null(legacy.Settings);
            Assert.Equal(1, legacy.Questions[0].CorrectAnswerIndex);
            var test = TestDocument.Parse("""{"Name":"Счёт","Settings":{"StartTime":"2030-10-25T10:00:00","TimeMinutes":40},"Questions":""" + Questions + "}");
            Assert.Equal("Счёт", test.Name);
            Assert.Equal(40, test.Settings!.TimeMinutes);
            Assert.Equal(new DateTime(2030, 10, 25, 10, 0, 0), test.Settings.StartTime);
            Assert.Single(test.Questions);
        }

        [Theory]
        [InlineData("2030-10-25T10:00:00")]
        [InlineData("2030-10-25T10:00:00Z")]
        [InlineData("2030-10-25T10:00:00+05:00")]
        public void ImportKeepsLocalWallTimeAndHonorsExplicitOffsets(string value)
        {
            var json = $$"""{"Settings":{"StartTime":"{{value}}"},"Questions":{{Questions}} }""";
            var date = TestDocument.Parse(json).Settings!.StartTime!.Value;
            Assert.Equal(DateTimeKind.Local, date.Kind);
            Assert.Equal(DateTimeOffset.Parse(value).LocalDateTime, date);
        }

        [Theory]
        [InlineData("""[{"Type":"Multiple","Text":"Вопрос","Options":["A","Б"],"CorrectAnswerIndices":[0,0]}]""")]
        [InlineData("""[{"Text":"Тест","Options":["один"],"CorrectAnswerIndex":0}]""")]
        [InlineData("[]")]
        [InlineData("{ }")]
        [InlineData("[null]")]
        [InlineData("""[{"Text":"Ошибка","Options":["А"],"CorrectAnswerIndex":3}]""")]
        public void InvalidTestsAreRejectedBeforeWriting(string json)
        {
            Assert.Throws<JsonException>(() => TestDocument.Parse(json));
        }
    }
}
