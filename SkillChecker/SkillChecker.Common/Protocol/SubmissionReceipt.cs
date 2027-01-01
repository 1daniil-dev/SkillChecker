namespace SkillChecker.Common.Protocol
{
    public enum ReviewStatus { Pending, Available, Unavailable }

    public sealed record SubmissionReceipt(Guid SubmissionId, double Score, int CorrectAnswers, int Total,
        ReviewStatus Review)
    {
        public void Validate(Guid expectedId, int questions)
        {
            if (SubmissionId != expectedId || Total != questions || CorrectAnswers < 0 || CorrectAnswers > Total ||
                !double.IsFinite(Score) || Score < 0 || Score > 100 || !Enum.IsDefined(Review))
                throw new ProtocolException("Подтверждение не соответствует отправленной работе.");
        }
    }
}
