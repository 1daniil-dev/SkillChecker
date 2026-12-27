using System.Text.Json;
using SkillChecker.Common.Models;

namespace SkillChecker.Tests
{
    public class TestDocumentValidationTests
    {
        private const string Single = """{"Text":"Выберите","Options":["А","Б"],"CorrectAnswerIndex":1}""";

        [Theory]
        [InlineData("null")]
        [InlineData("true")]
        [InlineData("[")]
        [InlineData("""{"Questions":null}""")]
        [InlineData("""{"Questions":"вопрос"}""")]
        [InlineData("""{"Questions":[42]}""")]
        public void RejectsMalformedDocument(string json)
        {
            Assert.ThrowsAny<JsonException>(() => TestDocument.Parse(json));
        }

        [Theory]
        [InlineData("""{"Text":"  ","Options":["А","Б"]}""")]
        [InlineData("""{"Text":"?","Type":"Other","Options":["А","Б"]}""")]
        [InlineData("""{"Text":"?","Options":null}""")]
        [InlineData("""{"Text":"?","Options":["А",null]}""")]
        [InlineData("""{"Text":"?","Options":["А"," "]}""")]
        [InlineData("""{"Text":"?","Options":["А","Б"],"CorrectAnswerIndex":-1}""")]
        [InlineData("""{"Text":"?","Options":["А","Б"],"CorrectAnswerIndex":2}""")]
        [InlineData("""{"Text":"?","Type":"Multiple","Options":["А","Б"],"CorrectAnswerIndices":null}""")]
        [InlineData("""{"Text":"?","Type":"Multiple","Options":["А","Б"],"CorrectAnswerIndices":[]}""")]
        [InlineData("""{"Text":"?","Type":"Multiple","Options":["А","Б"],"CorrectAnswerIndices":[0,-1]}""")]
        [InlineData("""{"Text":"?","Type":"Multiple","Options":["А","Б"],"CorrectAnswerIndices":[1,2]}""")]
        [InlineData("""{"Text":"?","Type":"Text","AcceptableAnswers":null}""")]
        [InlineData("""{"Text":"?","Type":"Text","AcceptableAnswers":[]}""")]
        [InlineData("""{"Text":"?","Type":"Text","AcceptableAnswers":["да"," "]}""")]
        public void InvalidSecondQuestionRejectsEntireDocument(string question)
        {
            var json = "[" + Single + "," + question + "]";
            Assert.Throws<JsonException>(() => TestDocument.Parse(json));
        }

        [Theory]
        [InlineData("""{"TimeMinutes":-1}""")]
        [InlineData("""{"TimeMinutes":1441}""")]
        [InlineData("""{"TimeMinutes":1.5}""")]
        [InlineData("""{"StartTime":"2030-02-30T12:00:00"}""")]
        public void RejectsInvalidSettingsWithValidQuestions(string settings)
        {
            var json = $$"""{"Questions":[{{Single}}],"Settings":{{settings}} }""";
            Assert.Throws<JsonException>(() => TestDocument.Parse(json));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(1440)]
        public void MixedQuestionTypesSurviveRoundTrip(int minutes)
        {
            var json = $$"""
                {
                    "name":"Разделители | и кавычки",
                    "settings":{"timeMinutes":{{minutes}}},
                    "questions":[
                        {{Single}},
                        {"text":"Несколько","type":"Multiple","options":["А","Б","В"],"correctAnswerIndices":[2,0]},
                        {"text":"Введите","type":"Text","acceptableAnswers":["Ёж","ёж | 1,2;3"]}
                    ]
                }
                """;
            var test = TestDocument.Parse(JsonSerializer.Serialize(TestDocument.Parse(json)));

            Assert.Equal("Разделители | и кавычки", test.Name);
            Assert.Equal(minutes, test.Settings!.TimeMinutes);
            Assert.Collection(test.Questions,
                q => Assert.Equal(1, q.CorrectAnswerIndex),
                q => Assert.Equal(new[] { 2, 0 }, q.CorrectAnswerIndices),
                q => Assert.Equal(new[] { "Ёж", "ёж | 1,2;3" }, q.AcceptableAnswers));
        }
    }
}
