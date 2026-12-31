using SkillChecker.Common.Models;

namespace SkillChecker.Tests
{
    public class TestExchangeTests
    {
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        [InlineData(6)]
        [InlineData(7)]
        public void AppliesOnlySelectedSettings(int mask)
        {
            bool duration = (mask & 1) != 0;
            bool start = (mask & 2) != 0;
            bool access = (mask & 4) != 0;
            var old = new TestSettings { TimeMinutes = 30, StartTime = DateTime.Today, Visible = true };
            var json = TestDocument.Export("Сети",
                [new Question { Text = "Вопрос", Options = ["Да", "Нет"], CorrectAnswerIndex = 0 }],
                new TestSettings { Visible = false }, duration, start, access);
            var document = TestDocument.Parse(json);
            var settings = document.ResolveSettings(old);
            Assert.Equal(duration ? 0 : 30, settings.TimeMinutes);
            Assert.Equal(start ? null : old.StartTime, settings.StartTime);
            Assert.Equal(!access, settings.Visible);
            Assert.False(document.ResolveSettings(null).Visible);
        }

        [Theory]
        [InlineData("{}", false, false)]
        [InlineData("{}", true, true)]
        [InlineData("{\"Visible\":true}", false, true)]
        [InlineData("{\"visible\":false}", true, false)]
        public void RespectsExplicitVisibility(string settings, bool current, bool expected)
        {
            var json = """{"Questions":[{"Text":"А","Options":["1","2"],"CorrectAnswerIndex":0}],"Settings":""" + settings + "}";
            Assert.Equal(expected, TestDocument.Parse(json).ResolveSettings(new TestSettings { Visible = current }).Visible);
        }
    }
}
