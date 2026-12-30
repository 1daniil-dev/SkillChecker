using SkillChecker.Common.Models;

namespace SkillCheckerServer
{
    public partial class Server
    {
        private TestResult CalculateResult(string studentName, string group, string testName, List<Question> questions, List<List<int>> selectedAnswers, List<string> textAnswers)
        {
            TestResult result = new TestResult();
            result.StudentName = studentName;
            result.Group = group;
            result.TestName = testName;
            result.Date = DateTime.Now;
            result.TotalQuestions = questions.Count;

            int correctCount = 0;
            for (int i = 0; i < questions.Count; i++)
            {
                StudentAnswer answer = new StudentAnswer();
                answer.QuestionText = questions[i].Text;
                answer.CorrectIndex = questions[i].CorrectAnswerIndex;
                answer.QuestionType = questions[i].Type;
                answer.Options = questions[i].Options;
                answer.CorrectIndices = questions[i].CorrectAnswerIndices;

                if (questions[i].Type == QuestionTypes.Text)
                {
                    string typed = i < textAnswers.Count ? textAnswers[i] : "";
                    answer.TextAnswer = typed;
                    answer.AcceptableAnswers = questions[i].AcceptableAnswers;
                    answer.SelectedIndex = -1;
                    answer.IsCorrect = AnswerChecker.CheckTextAnswer(typed, questions[i].AcceptableAnswers);
                    if (answer.IsCorrect) correctCount++;
                }
                else if (i < selectedAnswers.Count && selectedAnswers[i].Count > 0)
                {
                    if (questions[i].Type == QuestionTypes.Multiple)
                    {
                        answer.SelectedIndices = selectedAnswers[i];
                        answer.SelectedIndex = selectedAnswers[i][0];

                        answer.IsCorrect = AnswerChecker.CheckAnswer(selectedAnswers[i], questions[i].CorrectAnswerIndices, QuestionTypes.Multiple);
                        if (answer.IsCorrect) correctCount++;
                    }
                    else
                    {
                        answer.SelectedIndex = selectedAnswers[i][0];
                        answer.IsCorrect = AnswerChecker.CheckAnswer(selectedAnswers[i], new List<int> { questions[i].CorrectAnswerIndex }, QuestionTypes.Single);
                        if (answer.IsCorrect) correctCount++;
                    }
                }
                else
                {
                    answer.SelectedIndex = -1;
                    answer.IsCorrect = false;
                }

                result.Answers.Add(answer);
            }

            result.CorrectAnswers = correctCount;
            if (questions.Count > 0)
            {
                result.Score = Math.Round((double)correctCount / questions.Count * 100, 1);
            }

            return result;
        }
    }
}
