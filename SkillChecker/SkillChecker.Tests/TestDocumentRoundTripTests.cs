using SkillChecker.Common.Models;
using System.Text.Json;

namespace SkillChecker.Tests
{
    public class TestDocumentRoundTripTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void KeepsQuestionOrderAndKeysAcrossBothImportFormats(bool includeSettings)
        {
            var questions = new List<Question>
            {
                new() { Text = "Сеть", Options = ["LAN", "SQL"], CorrectAnswerIndex = 0 },
                new() { Text = "Протоколы", Type = QuestionTypes.Multiple,
                    Options = ["TCP", "LAN", "UDP"], CorrectAnswerIndices = [0, 2] },
                new() { Text = "Столица", Type = QuestionTypes.Text, AcceptableAnswers = ["Минск", "Minsk"] }
            };
            var json = includeSettings
                ? JsonSerializer.Serialize(new { Questions = questions, Settings = new TestSettings { TimeMinutes = 45, Visible = false } })
                : JsonSerializer.Serialize(questions);

            var document = TestDocument.Parse(json);

            Assert.Equal(JsonSerializer.Serialize(questions), JsonSerializer.Serialize(document.Questions));
            if (includeSettings)
            {
                Assert.Equal(45, document.Settings!.TimeMinutes);
                Assert.False(document.Settings.Visible);
            }
            else Assert.Null(document.Settings);
        }
    }
}
