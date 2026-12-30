using SkillChecker.Data;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using SkillChecker.Common.Models;
using SkillChecker.Teacher.Models;

namespace SkillChecker.Teacher.Views
{
    public partial class TestPreviewWindow : Window
    {
        private readonly List<PreviewQuestion> _items = new List<PreviewQuestion>();

        public TestPreviewWindow(TestLibrary library, string testName)
        {
            InitializeComponent();
            Title = "Предпросмотр — " + testName;
            TestNameText.Text = testName;
            LoadQuestions(library, testName);
            if (_items.Count == 0)
            {
                Workspace.Visibility = Visibility.Collapsed;
                ShowCorrectBox.IsEnabled = false;
                EmptyText.Visibility = Visibility.Visible;
                return;
            }

            QuestionsList.ItemsSource = _items;
            QuestionsList.SelectedIndex = 0;
        }

        private void LoadQuestions(TestLibrary library, string testName)
        {
            try
            {
                var questions = library.Read(testName, validate: false);
                foreach (Question question in questions)
                {
                    if (question == null || question.Text == null ||
                        (question.Type == QuestionTypes.Text ? question.AcceptableAnswers == null : question.Options == null) ||
                        (question.Type == QuestionTypes.Multiple && question.CorrectAnswerIndices == null))
                    {
                        throw new InvalidDataException("Проверьте вопрос " + (_items.Count + 1));
                    }
                    _items.Add(new PreviewQuestion(question, _items.Count + 1));
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is InvalidDataException)
            {
                _items.Clear();
                EmptyText.Text = "Не удалось открыть тест. " + ex.Message;
            }
        }

        private void QuestionChanged(object sender, SelectionChangedEventArgs e)
        {
            int index = QuestionsList.SelectedIndex;
            if (index < 0)
            {
                return;
            }
            QuestionPanel.DataContext = _items[index];
            PositionText.Text = $"Вопрос {index + 1} из {_items.Count}";
            PreviousButton.IsEnabled = index > 0;
            NextButton.IsEnabled = index < _items.Count - 1;
            QuestionScroll.ScrollToTop();
            QuestionsList.ScrollIntoView(_items[index]);
        }

        private void ChooseOption(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.DataContext is PreviewOption option &&
                QuestionsList.SelectedItem is PreviewQuestion question)
            {
                question.Select(option);
            }
        }

        private void Previous_Click(object sender, RoutedEventArgs e)
        {
            QuestionsList.SelectedIndex--;
        }

        private void Next_Click(object sender, RoutedEventArgs e)
        {
            QuestionsList.SelectedIndex++;
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
