using SkillChecker.Common.Protocol;

namespace SkillChecker.Tests
{
    public class StudentProgressTests
    {
        private readonly StudentProgress _student = new StudentProgress(Guid.NewGuid(), "Анна", "ИС");

        [Theory]
        [InlineData(StudentStage.Choosing, "", 0, 0, null)]
        [InlineData(StudentStage.Waiting, "Сети", 0, 0, null)]
        [InlineData(StudentStage.Testing, "Сети", 0, 20, 1200)]
        [InlineData(StudentStage.Testing, "Сети", 12, 20, null)]
        [InlineData(StudentStage.Reviewing, "Сети", 12, 20, 15)]
        [InlineData(StudentStage.Reviewing, "Сети", 20, 20, 0)]
        public void ValidStagesAllowSkippedQuestionsAndUnlimitedTime(
            StudentStage stage, string test, int answered, int total, int? seconds)
        {
            var progress = _student with
            {
                Stage = stage, TestName = test, Answered = answered, Total = total, SecondsLeft = seconds
            };
            Assert.True(progress.IsValid());
        }

        [Theory]
        [InlineData(StudentStage.Choosing, 0, 1, null)]
        [InlineData(StudentStage.Choosing, 0, 0, 30)]
        [InlineData(StudentStage.Waiting, 1, 20, null)]
        [InlineData(StudentStage.Waiting, 0, 0, 30)]
        [InlineData(StudentStage.Testing, -1, 20, 60)]
        [InlineData(StudentStage.Testing, 21, 20, 60)]
        [InlineData(StudentStage.Testing, 0, 0, 60)]
        [InlineData(StudentStage.Testing, 20, 20, -1)]
        [InlineData(StudentStage.Reviewing, 0, 0, null)]
        [InlineData(StudentStage.Reviewing, 1, 2, -1)]
        public void RejectsProgressInconsistentWithStage(StudentStage stage, int answered, int total, int? seconds)
        {
            var progress = _student with
            {
                Stage = stage, TestName = "Сети", Answered = answered, Total = total, SecondsLeft = seconds
            };
            Assert.False(progress.IsValid());
        }

        [Theory]
        [InlineData(StudentStage.Waiting, 0)]
        [InlineData(StudentStage.Testing, 20)]
        [InlineData(StudentStage.Reviewing, 20)]
        public void SelectedTestMustHaveName(StudentStage stage, int total)
        {
            var progress = _student with { Stage = stage, Total = total, TestName = "  " };
            Assert.False(progress.IsValid());
        }

        [Fact]
        public void RejectsMissingIdentityAndUnknownStage()
        {
            Assert.False((_student with { SessionId = Guid.Empty }).IsValid());
            Assert.False((_student with { StudentName = " " }).IsValid());
            Assert.False((_student with { Group = "" }).IsValid());
            Assert.False((_student with { Stage = (StudentStage)999, TestName = "Сети" }).IsValid());
        }

        [Fact]
        public void FieldLimitsAreInclusive()
        {
            var boundary = _student with
            {
                StudentName = new string('А', 256),
                Group = new string('Б', 128),
                TestName = new string('В', 256),
                Stage = StudentStage.Waiting
            };
            Assert.True(boundary.IsValid());
            Assert.False((boundary with { StudentName = boundary.StudentName + "А" }).IsValid());
            Assert.False((boundary with { Group = boundary.Group + "Б" }).IsValid());
            Assert.False((boundary with { TestName = boundary.TestName + "В" }).IsValid());
        }
    }
}
