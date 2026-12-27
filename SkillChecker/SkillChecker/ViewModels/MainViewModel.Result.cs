using SkillChecker.Common.Models;

namespace SkillChecker.ViewModels
{
    public partial class MainViewModel
    {
        private async void ShowResult(bool timedOut = false)
        {
            if (Busy || (AppState != AppState.Testing && AppState != AppState.Review))
            {
                return;
            }
            SaveCurrentAnswer();
            _testTimer.Stop();
            Busy = true;

            try
            {
                var submission = new Common.Protocol.Submission(StudentName, StudentGroup, _selectedTestName, _selectedAnswers, _textAnswers, _run?.Id);
                var result = await _clientService.SubmitAnswersAsync(submission);
                DisplayGrade(result, timedOut);
            }
            catch (Exception ex)
            {
                ResultScore = "Ошибка";
                ResultCorrect = "Не удалось получить результат. " + ex.Message;
                ResultItems = new List<ResultItem>();
                AppState = AppState.Result;
            }
            finally
            {
                if (!_awaitReview) EndConnection();
                Busy = false;
            }
        }

        private void EndConnection()
        {
            _progressTimer.Stop();
            _clientService.Disconnect();
            ConnectionNotice = "";
            _run = null;
        }

        private void DisplayGrade(Common.Protocol.Grade result, bool timedOut)
        {
            _awaitReview = _run != null && result.Answers.Count == 0;
            if (_awaitReview)
            {
                ResultScore = result.Score + "%";
                ResultCorrect = $"Верно {result.CorrectAnswers}/{_questions.Count}. Разбор появится после завершения тестирования для группы.";
                ResultItems = new List<ResultItem>();
                AppState = AppState.Result;
                return;
            }
            if (result.Answers.Count != _questions.Count)
                throw new InvalidOperationException("Сервер вернул неполный результат.");

            ResultScore = result.Score + "%";
            string reason = _run?.StoppedEarly == true ? "Преподаватель завершил тестирование. " : "Время вышло. ";
            ResultCorrect = (timedOut ? reason + "Ответы отправлены автоматически. " : "") +
                "Правильных ответов: " + result.CorrectAnswers + " из " + result.Answers.Count;

            IsPerfectScore = result.Score >= 100.0;

            if (result.Score >= 100.0) ScoreLevel = 5;
            else if (result.Score >= 90.0) ScoreLevel = 4;
            else if (result.Score >= 75.0) ScoreLevel = 3;
            else if (result.Score >= 50.0) ScoreLevel = 2;
            else if (result.Score >= 25.0) ScoreLevel = 1;
            else ScoreLevel = 0;

            List<ResultItem> items = new List<ResultItem>();
            for (int i = 0; i < _questions.Count; i++)
            {
                Question q = _questions[i];
                List<int> selectedList = i < _selectedAnswers.Count ? _selectedAnswers[i] : new List<int>();
                int correctIdx = result.Answers[i].CorrectIndices.Count > 0 ? result.Answers[i].CorrectIndices[0] : -1;
                bool isCorrect = result.Answers[i].IsCorrect;

                string selectedText = "";
                string correctText = "";

                if (q.Type == QuestionTypes.Text)
                {
                    string typed = i < _textAnswers.Count ? _textAnswers[i] : "";
                    selectedText = typed.Length > 0 ? typed : "Пропущен";

                    List<string> acceptable = result.Answers[i].AcceptableAnswers;
                    if (acceptable != null && acceptable.Count > 0)
                    {
                        for (int j = 0; j < acceptable.Count; j++)
                        {
                            if (j > 0) correctText += ", ";
                            correctText += acceptable[j];
                        }
                    }
                    else
                    {
                        correctText = "?";
                    }
                }
                else if (q.Type == QuestionTypes.Multiple)
                {
                    if (selectedList.Count > 0)
                    {
                        for (int j = 0; j < selectedList.Count; j++)
                        {
                            if (j > 0) selectedText += ", ";
                            int s = selectedList[j];
                            selectedText += s >= 0 && s < q.Options.Count ? q.Options[s] : "?";
                        }
                    }
                    else
                    {
                        selectedText = "Пропущен";
                    }

                    List<int> indices = result.Answers[i].CorrectIndices;
                    if (indices.Count > 0)
                    {
                        for (int j = 0; j < indices.Count; j++)
                        {
                            if (j > 0) correctText += ", ";
                            int c = indices[j];
                            correctText += c >= 0 && c < q.Options.Count ? q.Options[c] : "?";
                        }
                    }
                    else
                    {
                        correctText = correctIdx >= 0 && correctIdx < q.Options.Count ? q.Options[correctIdx] : "?";
                    }
                }
                else
                {
                    int selected = selectedList.Count > 0 ? selectedList[0] : -1;
                    selectedText = selected >= 0 && selected < q.Options.Count ? q.Options[selected] : "Пропущен";
                    correctText = correctIdx >= 0 && correctIdx < q.Options.Count ? q.Options[correctIdx] : "?";
                }

                ResultItem item = new ResultItem();
                item.Number = (i + 1).ToString();
                item.QuestionText = q.Text;
                item.SelectedAnswer = selectedText;
                item.CorrectAnswer = correctText;
                item.IsCorrect = isCorrect;
                items.Add(item);
            }

            ResultItems = items;
            AppState = AppState.Result;
        }
    }
}
