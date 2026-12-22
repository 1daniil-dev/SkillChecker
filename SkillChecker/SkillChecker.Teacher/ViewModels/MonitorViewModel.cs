using System.Collections.ObjectModel;
using System.ComponentModel;
using SkillChecker.Common.Protocol;
using SkillChecker.Teacher.Commands;
using SkillCheckerServer;

namespace SkillChecker.Teacher.ViewModels
{
    public sealed class MonitorRow : INotifyPropertyChanged
    {
        private LiveStudent _student;

        public MonitorRow(LiveStudent student) => _student = student;
        public StudentProgress Progress => _student.Progress;
        public string Test => Progress.TestName.Length == 0 ? "—" : Progress.TestName;
        public string Fraction => Progress.Total == 0 ? "—" : $"{Progress.Answered}/{Progress.Total}";
        public double Ratio => Progress.Total == 0 ? 0 : (double)Progress.Answered / Progress.Total;
        public string Time => Progress.SecondsLeft is int seconds ? $"{seconds / 60:D2}:{seconds % 60:D2}" : "—";

        public string Status => _student.Completed ? "Завершил" : !_student.Connected ? "Нет связи" :
            Progress.Stage switch
            {
                StudentStage.Waiting => "Ожидает",
                StudentStage.Testing => "Проходит",
                StudentStage.Reviewing => "Проверяет",
                _ => "Выбирает тест"
            };

        public event PropertyChangedEventHandler? PropertyChanged;

        public void Update(LiveStudent student)
        {
            if (_student == student) return;
            _student = student;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        }
    }

    public sealed class MonitorViewModel : INotifyPropertyChanged
    {
        private List<LiveStudent> _students = new();
        private string _group = "Все группы";
        private string _test = "Все тесты";
        private string _status = "Все статусы";

        public ObservableCollection<MonitorRow> Rows { get; } = new();
        public ObservableCollection<string> Groups { get; } = new() { "Все группы" };
        public ObservableCollection<string> Tests { get; } = new() { "Все тесты" };
        public string[] Statuses { get; } = { "Все статусы", "Выбирает тест", "Ожидает", "Проходит", "Проверяет", "Завершил", "Нет связи" };
        public string Group { get => _group; set => Select(ref _group, value, nameof(Group)); }
        public string Test { get => _test; set => Select(ref _test, value, nameof(Test)); }
        public string Status { get => _status; set => Select(ref _status, value, nameof(Status)); }

        public int Online { get; private set; }
        public int Active { get; private set; }
        public int Finished { get; private set; }
        public int Offline { get; private set; }
        public string EmptyText => _students.Count == 0 ? "Здесь появятся учащиеся после входа" : "По выбранным фильтрам никого нет";
        public RelayCommand Reset { get; }
        public event PropertyChangedEventHandler? PropertyChanged;

        public MonitorViewModel()
        {
            Reset = new RelayCommand(_ =>
            {
                Group = Groups[0];
                Test = Tests[0];
                Status = Statuses[0];
            });
        }

        private void Select(ref string field, string value, string name)
        {
            if (value == null || field == value) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            Refresh();
        }

        public void Update(List<LiveStudent> students)
        {
            if (_students.SequenceEqual(students)) return;
            _students = students;
            foreach (var student in students)
            {
                var progress = student.Progress;
                if (!Groups.Contains(progress.Group)) Groups.Add(progress.Group);
                if (progress.TestName.Length > 0 && !Tests.Contains(progress.TestName)) Tests.Add(progress.TestName);
            }
            Refresh();
        }

        private void Refresh()
        {
            Online = Active = Finished = Offline = 0;
            int index = 0;
            foreach (var student in _students)
            {
                var progress = student.Progress;
                if (Group != Groups[0] && Group != progress.Group || Test != Tests[0] && Test != progress.TestName)
                    continue;

                if (student.Completed) Finished++;
                else if (!student.Connected) Offline++;
                else
                {
                    Online++;
                    if (progress.Stage is StudentStage.Testing or StudentStage.Reviewing) Active++;
                }

                var row = new MonitorRow(student);
                if (Status != Statuses[0] && Status != row.Status) continue;
                if (index < Rows.Count) Rows[index].Update(student);
                else Rows.Add(row);
                index++;
            }
            while (Rows.Count > index) Rows.RemoveAt(Rows.Count - 1);
            foreach (string name in new[] { nameof(Online), nameof(Active), nameof(Finished), nameof(Offline), nameof(EmptyText) })
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
