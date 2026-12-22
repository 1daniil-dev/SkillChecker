namespace SkillChecker.Common.Protocol
{
    public enum StudentStage { Choosing, Waiting, Testing, Reviewing }

    public sealed record StudentProgress(Guid SessionId, string StudentName, string Group,
        StudentStage Stage = StudentStage.Choosing, string TestName = "",
        int Answered = 0, int Total = 0, int? SecondsLeft = null)
    {
        public bool IsValid()
        {
            if (SessionId == Guid.Empty || string.IsNullOrWhiteSpace(StudentName) || StudentName.Length > 256 ||
                string.IsNullOrWhiteSpace(Group) || Group.Length > 128 || TestName == null || TestName.Length > 256 ||
                !Enum.IsDefined(Stage) || Answered < 0 || Answered > Total || SecondsLeft < 0)
                return false;
            if (Stage != StudentStage.Choosing && string.IsNullOrWhiteSpace(TestName)) return false;
            return Stage is StudentStage.Testing or StudentStage.Reviewing
                ? Total > 0
                : Total == 0 && SecondsLeft == null;
        }
    }
}
