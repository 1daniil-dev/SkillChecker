using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using SkillChecker.Common.Models;
using SkillChecker.Teacher.Models;

namespace SkillChecker.Teacher.Views
{
    public partial class AccessView : UserControl
    {
        private sealed class Choice : INotifyPropertyChanged
        {
            private bool _selected;
            public TestInfo Test { get; }
            public string Status => Selected ? "●  Выбран" : "—";
            public bool Selected
            {
                get => _selected;
                set
                {
                    _selected = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Selected)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
                }
            }

            public Choice(TestInfo test, bool selected) { Test = test; _selected = selected; }
            public event PropertyChangedEventHandler? PropertyChanged;
        }

        private readonly List<Choice> _items = new();
        private List<Choice> _visible = new();
        public event Action? Cancelled;
        public event Action<List<string>>? Saved;
        public List<string> Selected => _items.Where(i => i.Selected).Select(i => i.Test.Name).ToList();

        public AccessView(IEnumerable<TestInfo> tests, List<string> allowed)
        {
            InitializeComponent();
            foreach (var test in tests.Where(t => t.QuestionCount > 0 && TestSettings.IsValidDuration(t.TimeMinutes)))
                _items.Add(new Choice(test, allowed.Count == 0 ? test.StatusLevel != 2 : allowed.Contains(test.Name)));
            if (allowed.Count > 0) Save.Content = "Сохранить";
            Filter();
        }

        private void Update()
        {
            int chosen = _visible.Count(i => i.Selected);
            All.IsChecked = chosen == 0 ? false : chosen == _visible.Count ? true : null;
            All.IsEnabled = _visible.Count > 0;
            Counter.Text = "Выбрано тестов: " + Selected.Count;
            Save.IsEnabled = Selected.Count > 0;
        }

        private void Filter()
        {
            string query = Search.Text.Trim();
            _visible = _items.Where(i => i.Test.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
            Choices.ItemsSource = _visible;
            Prompt.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Empty.Visibility = _visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Count.Text = _visible.Count.ToString();
            Update();
        }

        private void SelectionChanged(object sender, RoutedEventArgs e) => Update();
        private void SearchChanged(object sender, TextChangedEventArgs e) => Filter();

        private void SelectAll(object sender, RoutedEventArgs e)
        {
            foreach (var item in _visible) item.Selected = All.IsChecked == true;
            Update();
        }

        private void Clear(object sender, RoutedEventArgs e)
        {
            foreach (var item in _items) item.Selected = false;
            Update();
        }

        private void Help(object sender, RoutedEventArgs e) =>
            Desktop.NoticeWindow.Present("Выберите тесты и откройте доступ. Учащиеся сами выбирают время начала. После закрытия доступа начатые работы можно сдать.",
                "Самостоятельное прохождение", MessageBoxButton.OK, MessageBoxImage.Information);

        private void Preview(object sender, RoutedEventArgs e)
        {
            ShowCatalog(Window.GetWindow(this), _items.Where(i => i.Selected).Select(i => i.Test));
        }

        public static void ShowCatalog(Window owner, IEnumerable<TestInfo> tests)
        {
            var preview = new Window
            {
                Title = "Доступно учащимся", Owner = owner, Width = 620, Height = 470,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            preview.SetResourceReference(BackgroundProperty, "Canvas");
            preview.SetResourceReference(ForegroundProperty, "Ink");
            var list = new StackPanel { Margin = new Thickness(24) };
            list.Children.Add(new TextBlock { Text = "Выберите тест", FontSize = 24, FontWeight = FontWeights.SemiBold });
            foreach (var test in tests)
            {
                var card = new Border { CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 14, 0, 0), Padding = new Thickness(18) };
                card.SetResourceReference(BackgroundProperty, "Soft");
                var panel = new StackPanel();
                panel.Children.Add(new TextBlock { Text = test.Name, FontSize = 18, TextWrapping = TextWrapping.Wrap });
                panel.Children.Add(new TextBlock { Text = test.QuestionCountText + "  ·  " + test.LimitText, Margin = new Thickness(0, 5, 0, 0) });
                card.Child = panel;
                list.Children.Add(card);
            }
            if (list.Children.Count == 1) list.Children.Add(new TextBlock { Text = "Тесты не выбраны" });
            preview.Content = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            preview.ShowDialog();
        }

        private void Cancel(object sender, RoutedEventArgs e) => Cancelled?.Invoke();
        private void Open(object sender, RoutedEventArgs e) => Saved?.Invoke(Selected);
    }
}
