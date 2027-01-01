namespace SkillChecker.Common.Protocol
{
    public static class Commands
    {
        public const string GetTests = "GET_TESTS";
        public const string TestsList = "TESTS_LIST";
        public const string GetTest = "GET_TEST";
        public const string Remaining = "ATTEMPT_TIME";
        public const string AbandonAttempt = "ABANDON_ATTEMPT";
        public const string TestData = "TEST_DATA";
        public const string SubmitAnswers = "SUBMIT";
        public const string SubmitOnce = "SUBMIT_ONCE";
        public const string GetReview = "GET_REVIEW";
        public const string Review = "REVIEW";
        public const string Result = "RESULT";
        public const string CheckStart = "CHECK_START";
        public const string StartOk = "START_OK";
        public const string StartWait = "START_WAIT";
        public const string GetTestSettings = "GET_TEST_SETTINGS";
        public const string TestSettingsList = "TEST_SETTINGS";
        public const string Error = "ERROR";
    }
}
