using SkillChecker.Common.Models;

namespace SkillChecker.Tests
{
    public class TestNameRulesTests
    {
        [Theory]
        [InlineData("ScHeDuLe")]
        [InlineData("TEST_SETTINGS")]
        [InlineData("   ")]
        [InlineData("..")]
        [InlineData("Вопрос.")]
        [InlineData("A/B")]
        [InlineData("A:B")]
        [InlineData("A*B")]
        [InlineData("NUL")]
        [InlineData("con.txt")]
        [InlineData("Lpt1")]
        [InlineData("COM9.log")]
        [InlineData("COM³.log")]
        public void RejectsReservedOrInvalidNames(string name) => Assert.False(TestNameRules.IsValid(name));

        [Theory]
        [InlineData("schedule_1")]
        [InlineData("test_settings (копия)")]
        [InlineData("История. Тема 2")]
        [InlineData("COM10")]
        [InlineData("COM⁹.log")]
        public void AllowsOrdinaryNames(string name) => Assert.True(TestNameRules.IsValid(name));

        [Fact]
        public void LengthIncludesJsonExtension()
        {
            Assert.True(TestNameRules.IsValid(new string('А', 250)));
            Assert.False(TestNameRules.IsValid(new string('А', 251)));
        }
    }
}
