using SkillChecker.Common.Models;

namespace SkillChecker.Common.Protocol
{
    public static class TestTransferSize
    {
        public static string? Warning(string name, List<Question> questions)
        {
            var views = questions.ConvertAll(q => new QuestionView { Text = q.Text, Type = q.Type, Options = q.Options });
            var content = new TestContent(views, null, TestSettings.MaxMinutes, SupportsSubmissionRecovery: true)
            {
                AttemptId = Guid.Empty,
                SecondsLeft = TestSettings.MaxMinutes * 60
            };
            var warning = Check(name, "выдача вопросов", Commands.TestData, content);
            if (warning != null) return warning;

            // false длиннее true. Для балла оставляем место под дробную часть.
            var answers = questions.ConvertAll(q => new GradedAnswer(false,
                q.Type == QuestionTypes.Multiple ? q.CorrectAnswerIndices : [q.CorrectAnswerIndex], q.AcceptableAnswers));
            warning = Check(name, "разбор работы", Commands.Review, new Grade(99.99999999999999, answers.Count, answers));
            if (warning != null) return warning;

            return Check(name, "отправка выбранных вариантов", Commands.SubmitOnce,
                AnswerTemplate(name, questions, new string('\u0001', 256), new string('\u0001', 128)));
        }

        public static int TextCapacity(string name, List<Question> questions, string student, string group)
        {
            var template = AnswerTemplate(name, questions, student, group);
            return MessageLimits.MaxMessageBytes - ProtocolMessage.Request(Commands.SubmitOnce, template).ToUtf8().Length;
        }

        private static SubmissionAttempt AnswerTemplate(string name, List<Question> questions, string student, string group)
        {
            // Резервируем место для выбора вариантов даже при заполнении текста первым.
            var indices = questions.ConvertAll(q => q.Type == QuestionTypes.Multiple
                ? Enumerable.Range(0, q.Options.Count).ToList()
                : q.Type == QuestionTypes.Text ? new List<int>() : [q.Options.Count - 1]);
            var work = new Submission(student, group, name,
                indices, Enumerable.Repeat("", questions.Count).ToList()) { AttemptId = Guid.Empty };
            return new SubmissionAttempt(Guid.Empty, work);
        }

        private static string? Check(string name, string part, string command, object payload)
        {
            int length = ProtocolMessage.Request(command, payload).ToUtf8().Length;
            if (length <= MessageLimits.MaxMessageBytes) return null;
            return $"«{name}» — {part} может занять {length:N0} байт. Предел до сжатия — {MessageLimits.MaxMessageBytes:N0} байт. " +
                "Сократите тест или разделите его на несколько.";
        }
    }
}
