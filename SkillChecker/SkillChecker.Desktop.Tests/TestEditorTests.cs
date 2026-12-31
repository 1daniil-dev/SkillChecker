using System.IO;
using System.Windows;
using System.Windows.Controls;
using SkillChecker.Common.Models;
using SkillChecker.Teacher.Models;
using SkillChecker.Teacher.Views;

namespace SkillChecker.Desktop.Tests
{
    [Collection(nameof(WpfThread))]
    public sealed class TestEditorTests : IDisposable
    {
        private readonly WpfThread _wpf;
        private readonly string _folder = Directory.CreateTempSubdirectory("SkillChecker-Editor-").FullName;

        private readonly SkillChecker.Data.SqliteLibrary _library;
        private string DatabasePath => Path.Combine(_folder, "editor.db");

        public TestEditorTests(WpfThread wpf)
        {
            _wpf = wpf;
            SkillChecker.Data.StorageBootstrap.Initialize(DatabasePath);
            _library = new SkillChecker.Data.SqliteLibrary(DatabasePath);
        }

        private static T Control<T>(TestEditorWindow window, string name) =>
            Assert.IsType<T>(window.FindName(name));

        private static void Click(TestEditorWindow window, string name) =>
            Control<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        private static void FillSingle(EditorQuestion question)
        {
            question.Text = "  Сколько будет 2 + 2?  ";
            question.Options[0].Text = " 3 ";
            question.Options[1].Text = " 4 ";
            question.Options[1].IsCorrect = true;
        }

        private Task WithEditor(Action<TestEditorWindow> test) => _wpf.RunAsync(() =>
        {
            var editor = new TestEditorWindow(_library, null);
            try
            {
                Control<TextBox>(editor, "NameBox").Text = "Проверка";
                test(editor);
            }
            finally
            {
                editor.Close();
            }
        });

        [Theory]
        [InlineData("  ", "Введите название")]
        [InlineData("TeSt_SeTtiNGs", "недопустимо")]
        [InlineData("ScHeDuLe", "недопустимо")]
        [InlineData("NUL.txt", "недопустимо")]
        [InlineData("тест/номер", "недопустимо")]
        public Task InvalidNameDoesNotWriteFile(string name, string message) => WithEditor(editor =>
        {
            FillSingle(Assert.Single(editor.Questions));
            Control<TextBox>(editor, "NameBox").Text = name;
            Click(editor, "SaveButton");
            Assert.Contains(message, Control<TextBlock>(editor, "ErrorText").Text);
            Assert.Empty(_library.Names());
        });

        [Theory]
        [InlineData("Light", QuestionTypes.Single)]
        [InlineData("Dark", QuestionTypes.Multiple)]
        public Task DuplicateWarningIsVisibleInEditor(string theme, string type) => WithEditor(editor =>
        {
            using var palette = ExitDialog.UseTheme(theme);
            editor.Width = 960;
            editor.Height = 640;
            editor.ShowInTaskbar = false;
            editor.Show();
            var question = Assert.Single(editor.Questions);
            FillSingle(question);
            question.Type = type;
            question.Options[0].Text = "4";
            Click(editor, "SaveButton");
            editor.UpdateLayout();
            var error = Control<TextBlock>(editor, "ErrorText");
            Assert.True(error.IsVisible);
            Assert.Contains("Вопрос 1", error.Text);
            Assert.Contains("должны различаться", error.Text);
            Assert.Empty(_library.Names());
        });

        [Fact]
        public Task RemovingMiddleQuestionRenumbersAndSelectsNext() => WithEditor(editor =>
        {
            var first = Assert.Single(editor.Questions);
            Click(editor, "AddQuestionButton");
            Click(editor, "AddQuestionButton");
            var last = editor.Questions[2];
            var list = Control<ListView>(editor, "QuestionList");
            list.SelectedIndex = 1;
            Click(editor, "RemoveQuestionButton");
            Assert.Equal(new[] { first, last }, editor.Questions);
            Assert.Equal(new[] { 1, 2 }, editor.Questions.Select(q => q.Number));
            Assert.Same(last, list.SelectedItem);

            Click(editor, "RemoveQuestionButton");
            Click(editor, "RemoveQuestionButton");
            Click(editor, "SaveButton");
            Assert.Empty(editor.Questions);
            Assert.Contains("хотя бы один вопрос", Control<TextBlock>(editor, "ErrorText").Text);
            Assert.Empty(_library.Names());
        });

        [Theory]
        [InlineData(" ", "А", "Б", true, false, "не указан текст")]
        [InlineData("Вопрос", " ", "Б", false, true, "заполните все варианты")]
        [InlineData("Вопрос", "А", "Б", false, false, "отметьте правильный")]
        [InlineData("Вопрос", "4", " 4 ", true, false, "должны различаться")]
        [InlineData("Вопрос", "А", "Б", true, true, "только один")]
        public Task SaveSelectsInvalidQuestionWithoutWritingPartialTest(
            string text, string a, string b, bool first, bool second, string message) => WithEditor(editor =>
        {
            FillSingle(editor.Questions[0]);
            Click(editor, "AddQuestionButton");
            var invalid = editor.Questions[1];
            invalid.Text = text;
            invalid.Options[0].Text = a;
            invalid.Options[1].Text = b;
            invalid.Options[0].IsCorrect = first;
            invalid.Options[1].IsCorrect = second;
            var list = Control<ListView>(editor, "QuestionList");
            list.SelectedIndex = 0;
            Click(editor, "SaveButton");
            Assert.Same(invalid, list.SelectedItem);
            Assert.Contains(message, Control<TextBlock>(editor, "ErrorText").Text);
            Assert.Empty(_library.Names());
        });

        [Fact]
        public Task BlankLinesAreNotAcceptableTextAnswers() => WithEditor(editor =>
        {
            var question = Assert.Single(editor.Questions);
            question.Text = "Ответ";
            question.Type = QuestionTypes.Text;
            question.AcceptableText = "  \r\n\t";
            Click(editor, "SaveButton");
            Assert.Contains("допустимый ответ", Control<TextBlock>(editor, "ErrorText").Text);
            Assert.Empty(_library.Names());
        });

        private static void SaveDialog(TestEditorWindow window)
        {
            window.ShowInTaskbar = false;
            window.Opacity = 0;
            Exception? error = null;
            window.Loaded += (_, _) =>
            {
                error = Record.Exception(() => Click(window, "SaveButton"));
                if (window.IsVisible) window.Close();
            };
            var saved = window.ShowDialog();
            Assert.Null(error);
            Assert.True(saved, Control<TextBlock>(window, "ErrorText").Text);
        }

        [Fact]
        public Task CreateReopenAndEditPreservesAllQuestionTypes() => _wpf.RunAsync(() =>
        {
            var editor = new TestEditorWindow(_library, null);
            Control<TextBox>(editor, "NameBox").Text = " Проверка ";
            FillSingle(editor.Questions[0]);
            Click(editor, "AddQuestionButton");
            var multiple = editor.Questions[1];
            multiple.Text = "Нечётные";
            multiple.Type = QuestionTypes.Multiple;
            Click(editor, "AddOptionButton");
            for (int i = 0; i < 3; i++)
            {
                multiple.Options[i].Text = (i + 1).ToString();
                multiple.Options[i].IsCorrect = i != 1;
            }
            Click(editor, "AddQuestionButton");
            var text = editor.Questions[2];
            text.Text = "Столица Италии";
            text.Type = QuestionTypes.Text;
            text.AcceptableText = " Рим \r\n \n Roma ";
            SaveDialog(editor);

            Assert.Equal("Проверка", Assert.Single(_library.Names()));
            var original = _library.Read("Проверка");
            Assert.Equal("Сколько будет 2 + 2?", original[0].Text);
            Assert.Equal(new[] { "3", "4" }, original[0].Options);
            Assert.Equal(1, original[0].CorrectAnswerIndex);
            Assert.Equal(new[] { 0, 2 }, original[1].CorrectAnswerIndices);
            Assert.Equal(new[] { "Рим", "Roma" }, original[2].AcceptableAnswers);

            var reopened = new TestEditorWindow(_library, "Проверка");
            Assert.True(Control<TextBox>(reopened, "NameBox").IsReadOnly);
            Assert.True(reopened.Questions[0].Options[1].IsCorrect);
            Assert.Equal(new[] { true, false, true }, reopened.Questions[1].Options.Select(o => o.IsCorrect));
            Assert.Equal("Рим\nRoma", reopened.Questions[2].AcceptableText);
            reopened.Questions[0].Text = "Дважды два";
            SaveDialog(reopened);
            var modified = _library.Read("Проверка");
            Assert.Equal("Дважды два", modified[0].Text);
            Assert.Equal(new[] { 0, 2 }, modified[1].CorrectAnswerIndices);
            Assert.Equal(new[] { "Рим", "Roma" }, modified[2].AcceptableAnswers);
        });

        public void Dispose()
        {
            SkillChecker.Data.StorageBootstrap.Release(DatabasePath);
            Directory.Delete(_folder, true);
        }
    }
}
