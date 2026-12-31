using System.Windows;
using System.Windows.Controls;
using SkillChecker.Teacher.Models;

namespace SkillChecker.Teacher.Views
{
    public partial class ExcelNameEditor : UserControl
    {
        private ExcelFileName _parts = new(null, null, null);
        private bool _manual;
        private bool _updating;
        private bool _group = true, _test = true, _date = true;

        public ExcelNameEditor() => InitializeComponent();

        public string FileName => Input.Text + ".xlsx";
        public bool IsValid => ErrorText.Text.Length == 0;
        public event Action? ValidityChanged;

        public void SetParts(ExcelFileName parts)
        {
            _parts = parts;
            SetAvailability(GroupPart, parts.Group, "Нет общей группы для выбранных работ");
            SetAvailability(TestPart, parts.Test, "Нет общего теста для выбранных работ");
            SetAvailability(DatePart, parts.Date?.ToString("dd.MM.yyyy"), "Работы относятся к разным датам");
            if (!_manual) UpdateName();
        }

        private static void SetAvailability(CheckBox button, string? value, string reason)
        {
            button.IsEnabled = !string.IsNullOrWhiteSpace(value);
            button.ToolTip = button.IsEnabled ? value : reason;
        }

        private void PartsChanged(object sender, RoutedEventArgs e)
        {
            if (_updating) return;
            if (sender == GroupPart) _group = GroupPart.IsChecked == true;
            if (sender == TestPart) _test = TestPart.IsChecked == true;
            if (sender == DatePart) _date = DatePart.IsChecked == true;
            UpdateName();
        }

        private void RestoreName(object sender, RoutedEventArgs e)
        {
            _group = _test = _date = true;
            UpdateName();
        }

        private void UpdateName()
        {
            _updating = true;
            _manual = false;
            GroupPart.IsChecked = _group && GroupPart.IsEnabled;
            TestPart.IsChecked = _test && TestPart.IsEnabled;
            DatePart.IsChecked = _date && DatePart.IsEnabled;
            Input.Text = _parts.Build(_group, _test, _date);
            Input.ScrollToHome();
            _updating = false;
            ValidateName();
        }

        private void InputChanged(object sender, TextChangedEventArgs e)
        {
            if (_updating) return;
            _manual = true;
            _group = _test = _date = false;
            _updating = true;
            GroupPart.IsChecked = TestPart.IsChecked = DatePart.IsChecked = false;
            _updating = false;
            ValidateName();
        }

        private void ValidateName()
        {
            Hint.Visibility = _manual ? Visibility.Collapsed : Visibility.Visible;
            Restore.Visibility = _manual ? Visibility.Visible : Visibility.Collapsed;
            ErrorText.Text = ExcelFileName.Error(Input.Text) ?? "";
            UpdateBorder();
            ValidityChanged?.Invoke();
        }

        private void FocusChanged(object sender, DependencyPropertyChangedEventArgs e) => UpdateBorder();

        private void UpdateBorder() => Field.SetResourceReference(Border.BorderBrushProperty,
            !IsValid ? "Bad" : Input.IsKeyboardFocused ? "AccentText" : "FieldLine");
    }
}
