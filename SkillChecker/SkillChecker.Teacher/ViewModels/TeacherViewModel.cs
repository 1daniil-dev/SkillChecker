using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Data;
using Microsoft.Win32;
using SkillChecker.Common.Models;
using SkillChecker.Common.Protocol;
using SkillChecker.Data;
using SkillChecker.Teacher.Commands;
using SkillChecker.Teacher.Models;
using SkillChecker.Teacher.Services;
using SkillCheckerServer;

namespace SkillChecker.Teacher.ViewModels
{
    public partial class TeacherViewModel : INotifyPropertyChanged
    {
        public Dashboard Overview { get; private set; } = new Dashboard(Array.Empty<ResultRow>());

        private readonly System.Windows.Threading.DispatcherTimer _scheduleTimer = new System.Windows.Threading.DispatcherTimer();
        private DateTime? _nextStart;
        private readonly System.Threading.CancellationTokenSource _discoveryStop = new();
        private const int ServerPort = 9000;

        private readonly Server _server = new Server(ServerPort);
        private List<string> _ipList = new List<string>();

        private string _serverStatusText = "Сервер остановлен";
        private bool _isServerRunning;
        private string _ipAddressText = "";
        private string _portText = "";
        private enum CopyTarget { Address, LessonCode }
        private CopyTarget? _copyTarget;
        private bool _copySucceeded;
        private string _testSearch = "";
        private int _testFilter;
        private string _totalValue = "0";
        private string _averageValue = "—";
        private string _bestValue = "—";
        private string _worstValue = "—";
        private string _searchText = "";
        private string _dateSortLabel = "По дате";
        private string _scoreSortLabel = "По баллу";
        private string _emptyText = "Пока никто не сдал";
        private string _sortField = "date";
        private bool _sortAscending;
        private ResultRow? _selectedResult;
        public ListCollectionView TestsView { get; }

        public ObservableCollection<TestInfo> Tests { get; } = new ObservableCollection<TestInfo>();
        public ObservableCollection<ResultRow> Results { get; } = new ObservableCollection<ResultRow>();
        public ObservableCollection<AnswerRow> SelectedAnswers { get; } = new ObservableCollection<AnswerRow>();
        public ICollectionView ResultsView { get; }

        public RelayCommand CopyAddressCommand { get; }
        public RelayCommand CopyLessonCodeCommand { get; }
        public RelayCommand CreateTestCommand { get; }
        public RelayCommand EditTestCommand { get; }
        public RelayCommand SettingsTestCommand { get; }
        public RelayCommand PreviewTestCommand { get; }
        public RelayCommand DuplicateTestCommand { get; }
        public RelayCommand DeleteTestCommand { get; }
        public RelayCommand ImportTestCommand { get; }
        public RelayCommand RefreshTestsCommand { get; }
        public RelayCommand RefreshResultsCommand { get; }
        public RelayCommand ExportResultsCommand { get; }
        public RelayCommand ClearResultsCommand { get; }
        public RelayCommand DeleteResultCommand { get; }
        public RelayCommand SortByDateCommand { get; }
        public RelayCommand SortByScoreCommand { get; }

        public event Action<string?>? OpenEditorRequested;
        public event Action<string>? OpenSettingsRequested;
        public event Action<string>? OpenPreviewRequested;
        public event Action? OpenExportRequested;
        public event PropertyChangedEventHandler? PropertyChanged;

        public MonitorViewModel Monitoring { get; } = new();

        public TeacherViewModel()
        {
            CopyAddressCommand = new RelayCommand(async _ => await CopyAsync(CopyTarget.Address, _ipList[0] + "\n" + ServerPort));
            CopyLessonCodeCommand = new RelayCommand(async _ =>
            {
                if (IsServerRunning && _server.Lesson.Code is string code)
                    await CopyAsync(CopyTarget.LessonCode, code);
            }, _ => IsServerRunning && _server.Lesson.Code != null);
            CreateTestCommand = new RelayCommand(p => OpenEditorRequested?.Invoke(null));
            TestsView = new ListCollectionView(Tests);
            TestsView.SortDescriptions.Add(new SortDescription(nameof(TestInfo.Name), ListSortDirection.Ascending));
            TestsView.Filter = item => item is TestInfo test &&
                (TestFilter == 0 || test.StatusLevel == TestFilter - 1) &&
                test.Name.Contains(TestSearch.Trim(), StringComparison.OrdinalIgnoreCase);

            EditTestCommand = TestAction(test => OpenEditorRequested?.Invoke(test.Name));
            SettingsTestCommand = TestAction(test => OpenSettingsRequested?.Invoke(test.Name));
            PreviewTestCommand = TestAction(test => OpenPreviewRequested?.Invoke(test.Name));
            DuplicateTestCommand = TestAction(DuplicateTest);
            DeleteTestCommand = TestAction(DeleteTest);
            ImportTestCommand = new RelayCommand(p => ImportTest());
            RefreshTestsCommand = new RelayCommand(p => LoadTests());
            RefreshResultsCommand = new RelayCommand(p => LoadResults());
            ExportResultsCommand = new RelayCommand(p => OpenExportRequested?.Invoke(), p => Results.Count > 0);
            ClearResultsCommand = new RelayCommand(p => ClearResults(), p => Results.Count > 0 || History.Count > 0);
            DeleteResultCommand = new RelayCommand(p => DeleteResult(), p => SelectedResult != null);
            SortByDateCommand = new RelayCommand(p => SortBy("date"));
            SortByScoreCommand = new RelayCommand(p => SortBy("score"));

            ResultsView = CollectionViewSource.GetDefaultView(Results);
            ResultsView.Filter = FilterResult;
            ApplySort();

            _scheduleTimer.Interval = TimeSpan.FromSeconds(1);
            _scheduleTimer.Tick += (sender, args) =>
            {
                Monitoring.Update(_server.Monitor.Snapshot());
                try { RefreshRoom(); }
                catch (Exception ex)
                {
                    _scheduleTimer.Stop();
                    SkillChecker.Desktop.NoticeWindow.Present("Не удалось обновить тестирование. " + ex.Message,
                        "SkillChecker", MessageBoxButton.OK, MessageBoxImage.Warning);
                    _scheduleTimer.Start();
                }
                OnPropertyChanged(nameof(LessonLabel));
                OnPropertyChanged(nameof(RoomCode));
                if (_nextStart <= DateTime.Now) LoadTests();
            };
            ShowAddresses();
            try
            {
                _server.InitializeStorage();
                LoadTests();
                LoadResults();
                StartServer();
            }
            catch (Exception ex)
            {
                SkillChecker.Desktop.NoticeWindow.Present("Не удалось запустить сервер: " + ex.Message, "SkillChecker", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public string ServerStatusText
        {
            get => _serverStatusText;
            set { _serverStatusText = value; OnPropertyChanged(); }
        }

        public bool IsServerRunning
        {
            get => _isServerRunning;
            set { _isServerRunning = value; OnPropertyChanged(); }
        }

        public string IpAddressText
        {
            get => _ipAddressText;
            set { _ipAddressText = value; OnPropertyChanged(); }
        }

        public string PortText
        {
            get => _portText;
            set { _portText = value; OnPropertyChanged(); }
        }

        public string AddressLabel => _copyTarget == CopyTarget.Address
            ? (_copySucceeded ? "IP и порт скопированы" : "Ошибка копирования")
            : "Порт " + PortText;

        private RelayCommand TestAction(Action<TestInfo> action)
        {
            return new RelayCommand(parameter =>
            {
                if (parameter is TestInfo test && Tests.Contains(test)) action(test);
            }, parameter => parameter is TestInfo);
        }

        public string TestSearch
        {
            get => _testSearch;
            set
            {
                _testSearch = value ?? "";
                OnPropertyChanged();
                TestsView.Refresh();
            }
        }

        public int TestFilter
        {
            get => _testFilter;
            set
            {
                _testFilter = value;
                OnPropertyChanged();
                TestsView.Refresh();
            }
        }
        public string TotalValue
        {
            get => _totalValue;
            set { _totalValue = value; OnPropertyChanged(); }
        }

        public string AverageValue
        {
            get => _averageValue;
            set { _averageValue = value; OnPropertyChanged(); }
        }

        public string BestValue
        {
            get => _bestValue;
            set { _bestValue = value; OnPropertyChanged(); }
        }

        public string WorstValue
        {
            get => _worstValue;
            set { _worstValue = value; OnPropertyChanged(); }
        }

        public string SearchText
        {
            get => _searchText;
            set
            {
                _searchText = value ?? "";
                OnPropertyChanged();
                ResultsView.Refresh();
                RefreshFilteredStats();
            }
        }

        public string DateSortLabel
        {
            get => _dateSortLabel;
            set { _dateSortLabel = value; OnPropertyChanged(); }
        }

        public string ScoreSortLabel
        {
            get => _scoreSortLabel;
            set { _scoreSortLabel = value; OnPropertyChanged(); }
        }

        public string EmptyText
        {
            get => _emptyText;
            set { _emptyText = value; OnPropertyChanged(); }
        }

        public ResultRow? SelectedResult
        {
            get => _selectedResult;
            set
            {
                _selectedResult = value;
                BuildAnswerRows(_selectedResult);
                OnPropertyChanged();
            }
        }

        public string LessonLabel => _copyTarget == CopyTarget.LessonCode
            ? (_copySucceeded ? "Скопировано ✓" : "Не удалось")
            : (_server.Lesson.Code is string code ? "Код " + code.Insert(3, " ") : "Вход без кода");
        public string RoomCode => LessonLabel.StartsWith("Код ") ? LessonLabel.Substring(4) : LessonLabel;
        public string LessonAction => _server.Lesson.Code == null ? "Включить код" : "Отключить код";

        public void ToggleLessonCode()
        {
            bool enable = _server.Lesson.Code == null;
            if (!enable && Desktop.NoticeWindow.Present(
                "До перезапуска приложения любой пользователь в сети сможет войти без кода. " +
                "При первом подключении компьютер учащегося автоматически доверится найденному серверу. " +
                "Если кто-то выдаст себя за преподавателя, учащийся может подключиться к нему.\n\n" +
                "Соединение останется зашифрованным. Отключить код для новых подключений?",
                "Отключить код занятия?", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
            _server.Lesson.SetRequired(enable);
            if (_copyTarget == CopyTarget.LessonCode) _copyTarget = null;
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            OnPropertyChanged(nameof(LessonLabel));
            OnPropertyChanged(nameof(RoomCode));
            OnPropertyChanged(nameof(CodeHint));
            OnPropertyChanged(nameof(LessonAction));
        }
        public string TestsFolderPath { get => _server.TestsFolderPath; }

        public ShutdownStatus? GetShutdownStatus() => IsServerRunning ? _server.GetShutdownStatus() : null;

        public void Stop()
        {
            _scheduleTimer.Stop();
            _discoveryStop.Cancel();
            _server.Stop();
        }

        public void RefreshAfterEditor()
        {
            _server.LoadAllTests();
            LoadTests();
        }

        public TestSettings? GetTestSettingsFor(string testName)
        {
            Dictionary<string, TestSettings> settings = _server.GetTestSettings();
            TestSettings? result;
            if (settings.TryGetValue(testName, out result))
            {
                return result;
            }
            return null;
        }

        public void SaveSettingsForTest(string testName, DateTime? startTime, int timeMinutes, bool visible)
        {
            _server.SaveTestSettings(testName, startTime, timeMinutes, visible);
            LoadTests();
        }

        public void RemoveSettingsForTest(string testName)
        {
            _server.RemoveTestSettings(testName);
            LoadTests();
        }

        private void StartServer()
        {
            _server.ResultSubmitted += OnResultSubmitted;
            _server.OpenAccess(Array.Empty<string>());
            _server.Start();
            IsServerRunning = true;
            ServerStatusText = "Сервер запущен";
            _ = AnnounceServerAsync();
        }

        private async Task AnnounceServerAsync()
        {
            try
            {
                using var socket = new UdpClient(ServerDiscovery.Port);
                await ServerDiscovery.RespondAsync(socket, ServerPort, Environment.MachineName, _discoveryStop.Token);
            }
            catch (OperationCanceledException) when (_discoveryStop.IsCancellationRequested) { }
            catch (SocketException)
            {
                ServerStatusText = "Сервер работает · вход по IP";
            }
        }

        private void OnResultSubmitted(TestResult result, string fileName)
        {
            Application.Current.Dispatcher.InvokeAsync(() =>
            {
                Results.Insert(0, ToRow(result, fileName));
                RefreshStats();
            });
        }

        private void ShowAddresses()
        {
            _ipList = GetLocalIps();
            if (_ipList.Count == 0)
            {
                _ipList.Add("127.0.0.1");
            }
            string ipText = "";
            for (int i = 0; i < _ipList.Count; i++)
            {
                if (i > 0)
                {
                    ipText += "\n";
                }
                ipText += _ipList[i];
            }
            IpAddressText = ipText;
            PortText = ServerPort.ToString();
        }

        private List<string> GetLocalIps()
        {
            List<string> ipList = new List<string>();
            NetworkInterface[] interfaces = NetworkInterface.GetAllNetworkInterfaces();
            for (int i = 0; i < interfaces.Length; i++)
            {
                NetworkInterface ni = interfaces[i];
                if (ni.OperationalStatus != OperationalStatus.Up)
                {
                    continue;
                }
                if (ni.NetworkInterfaceType != NetworkInterfaceType.Ethernet &&
                    ni.NetworkInterfaceType != NetworkInterfaceType.Wireless80211)
                {
                    continue;
                }

                IPInterfaceProperties props = ni.GetIPProperties();
                UnicastIPAddressInformationCollection addresses = props.UnicastAddresses;
                foreach (UnicastIPAddressInformation addr in addresses)
                {
                    if (addr.Address.AddressFamily == AddressFamily.InterNetwork)
                    {
                        ipList.Add(addr.Address.ToString());
                    }
                }
            }
            return ipList;
        }

        private int _copyVersion;

        private void ShowCopyFeedback(CopyTarget? target)
        {
            _copyTarget = target;
            OnPropertyChanged(nameof(LessonLabel));
            OnPropertyChanged(nameof(RoomCode));
            OnPropertyChanged(nameof(AddressLabel));
        }

        private async Task CopyAsync(CopyTarget target, string text)
        {
            int version = ++_copyVersion;
            try
            {
                Clipboard.SetText(text);
                _copySucceeded = true;
            }
            catch
            {
                _copySucceeded = false;
            }
            ShowCopyFeedback(target);
            await Task.Delay(2000);
            if (version == _copyVersion) ShowCopyFeedback(null);
        }

        private void LoadTests()
        {
            _scheduleTimer.Stop();
            _nextStart = null;
            Tests.Clear();
            Directory.CreateDirectory(_server.TestsFolderPath);
            Dictionary<string, TestSettings> settings = _server.GetTestSettings();
            string[] files = Directory.GetFiles(_server.TestsFolderPath, "*.json");
            for (int i = 0; i < files.Length; i++)
            {
                string name = Path.GetFileNameWithoutExtension(files[i]);
                if (!TestNameRules.IsValid(name))
                {
                    continue;
                }

                TestInfo info = new TestInfo();
                info.Name = name;

                try
                {
                    string json = File.ReadAllText(files[i], Encoding.UTF8);
                    info.QuestionCount = TestDocument.ReadQuestions(json).Count;
                }
                catch (Exception ex)
                {
                    info.StatusText = "Ошибка";
                    info.StatusLevel = 3;
                    info.DetailsText = ex.Message;
                    Tests.Add(info);
                    continue;
                }

                TestSettings? settingsItem;
                if (settings.TryGetValue(info.Name, out settingsItem))
                {
                    info.StartTime = settingsItem.StartTime;
                    info.TimeMinutes = settingsItem.TimeMinutes;
                    if (!TestSettings.IsValidDuration(settingsItem.TimeMinutes))
                    {
                        info.StatusText = "Ошибка лимита";
                        info.StatusLevel = 3;
                        info.DetailsText = "Откройте настройки теста и исправьте длительность или отключите лимит.";
                        Tests.Add(info);
                        continue;
                    }
                    if (!settingsItem.Visible)
                    {
                        info.StatusText = "Без предвыбора";
                        info.StatusLevel = 2;
                    }
                    else if (settingsItem.StartTime != null && settingsItem.StartTime.Value > DateTime.Now)
                    {
                        info.StatusText = "Есть дата";
                        info.StatusLevel = 1;
                        if (!_nextStart.HasValue || settingsItem.StartTime < _nextStart)
                        {
                            _nextStart = settingsItem.StartTime;
                        }
                    }
                    else
                    {
                        info.StatusText = "Готов";
                        info.StatusLevel = 0;
                    }

                    string details = "";
                    if (settingsItem.StartTime != null)
                    {
                        details = "Начало: " + settingsItem.StartTime.Value.ToString("dd.MM HH:mm");
                    }
                    if (settingsItem.TimeMinutes > 0)
                    {
                        if (details.Length > 0)
                        {
                            details += " · ";
                        }
                        details += "Лимит: " + settingsItem.TimeMinutes + " мин";
                    }
                    info.DetailsText = details;
                }

                Tests.Add(info);
            }

            OnPropertyChanged(nameof(OpenTests));
            _scheduleTimer.Start();
        }

        private void LoadResults()
        {
            Results.Clear();
            List<ResultRow> list = new List<ResultRow>();
            using (AppDbContext db = new AppDbContext(_server.DbPath))
            {
                foreach (ResultEntity entity in db.Results)
                {
                    list.Add(ToRow(entity));
                }
            }
            list.Sort((a, b) => b.Date.CompareTo(a.Date));
            for (int i = 0; i < list.Count; i++)
            {
                Results.Add(list[i]);
            }
            RefreshStats();
        }

        private ResultRow ToRow(TestResult result, string fileName)
        {
            ResultRow row = new ResultRow();
            row.RunId = result.RunId;
            row.ParticipantId = result.ParticipantId;
            row.StudentName = result.StudentName;
            row.Group = result.Group;
            row.TestName = result.TestName;
            row.Date = result.Date;
            row.Score = result.Score;
            row.CorrectAnswers = result.CorrectAnswers;
            row.TotalQuestions = result.TotalQuestions;
            row.FileName = fileName;
            row.Answers = new List<StudentAnswer>(result.Answers);
            return row;
        }

        private ResultRow ToRow(ResultEntity entity)
        {
            ResultRow row = new ResultRow();
            row.RunId = entity.RunId;
            row.ParticipantId = entity.ParticipantId;
            row.StudentName = entity.StudentName;
            row.Group = entity.Group;
            row.TestName = entity.TestName;
            row.Date = entity.Date;
            row.Score = entity.Score;
            row.CorrectAnswers = entity.CorrectAnswers;
            row.TotalQuestions = entity.TotalQuestions;
            row.FileName = entity.SourceFile;

            try
            {
                JsonSerializerOptions options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                List<StudentAnswer>? answers = JsonSerializer.Deserialize<List<StudentAnswer>>(entity.AnswersJson, options);
                if (answers != null)
                {
                    row.Answers = answers;
                }
            }
            catch
            {
                row.Answers = new List<StudentAnswer>();
            }
            return row;
        }

        private void BuildAnswerRows(ResultRow? row)
        {
            SelectedAnswers.Clear();
            if (row == null)
            {
                return;
            }

            List<Question>? questions = null;
            try
            {
                string path = Path.Combine(_server.TestsFolderPath, row.TestName + ".json");
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    JsonSerializerOptions options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                    questions = JsonSerializer.Deserialize<List<Question>>(json, options);
                }
            }
            catch
            {
                questions = null;
            }

            for (int i = 0; i < row.Answers.Count; i++)
            {
                StudentAnswer answer = row.Answers[i];
                AnswerRow item = new AnswerRow();
                item.Number = i + 1;
                item.QuestionText = answer.QuestionText;
                item.IsCorrect = answer.IsCorrect;

                Question? question = null;
                if (answer.Options != null)
                {
                    question = new Question { Options = answer.Options, CorrectAnswerIndices = answer.CorrectIndices };
                }
                else if (questions != null && questions.Count == row.Answers.Count)
                {
                    question = questions[i];
                }

                if (answer.QuestionType == QuestionTypes.Text)
                {
                    item.YourAnswer = answer.TextAnswer.Length > 0 ? answer.TextAnswer : "(нет ответа)";
                    if (answer.AcceptableAnswers.Count > 0)
                    {
                        item.CorrectAnswer = string.Join(", ", answer.AcceptableAnswers);
                    }
                    else
                    {
                        item.CorrectAnswer = "(не указан)";
                    }
                }
                else if (answer.QuestionType == QuestionTypes.Multiple)
                {
                    item.YourAnswer = FormatIndices(answer.SelectedIndices, question != null ? question.Options : null);
                    if (question != null && question.CorrectAnswerIndices.Count > 0)
                    {
                        item.CorrectAnswer = FormatIndices(question.CorrectAnswerIndices, question.Options);
                    }
                    else
                    {
                        item.CorrectAnswer = FormatIndices(new List<int> { answer.CorrectIndex }, question != null ? question.Options : null);
                    }
                }
                else
                {
                    item.YourAnswer = FormatIndices(new List<int> { answer.SelectedIndex }, question != null ? question.Options : null);
                    item.CorrectAnswer = FormatIndices(new List<int> { answer.CorrectIndex }, question != null ? question.Options : null);
                }

                SelectedAnswers.Add(item);
            }
        }

        private string FormatIndices(List<int> indices, List<string>? options)
        {
            if (indices == null || indices.Count == 0)
            {
                return "(нет ответа)";
            }
            if (indices.Count == 1 && indices[0] < 0)
            {
                return "(нет ответа)";
            }

            string text = "";
            for (int i = 0; i < indices.Count; i++)
            {
                int index = indices[i];
                string part;
                if (options != null && index >= 0 && index < options.Count)
                {
                    part = (char)(1040 + index) + ") " + options[index];
                }
                else if (index >= 0)
                {
                    part = "вариант " + (index + 1);
                }
                else
                {
                    part = "(нет)";
                }
                if (i > 0)
                {
                    text += ", ";
                }
                text += part;
            }
            return text;
        }

        private void DeleteResult()
        {
            if (SelectedResult == null)
            {
                return;
            }

            MessageBoxResult answer = SkillChecker.Desktop.NoticeWindow.Present("Удалить результат «" + SelectedResult.StudentName + " — " + SelectedResult.TestName + "»?", "SkillChecker", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            string filePath = Path.Combine(_server.ResultsFolderPath, SelectedResult.FileName);
            if (SelectedResult.FileName.Length > 0 && File.Exists(filePath))
            {
                File.Delete(filePath);
            }

            using (AppDbContext db = new AppDbContext(_server.DbPath))
            {
                ResultEntity? target = null;
                foreach (ResultEntity entity in db.Results)
                {
                    if (entity.SourceFile == SelectedResult.FileName)
                    {
                        target = entity;
                        break;
                    }
                }
                if (target != null)
                {
                    db.Results.Remove(target);
                    db.SaveChanges();
                }
            }

            Results.Remove(SelectedResult);
            SelectedResult = null;
            RefreshStats();
        }

        private bool FilterResult(object item)
        {
            ResultRow? row = item as ResultRow;
            if (row == null)
            {
                return false;
            }
            if (_searchText.Length == 0)
            {
                return true;
            }
            if (row.StudentName.IndexOf(_searchText, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
            if (row.Group.IndexOf(_searchText, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
            if (row.TestName.IndexOf(_searchText, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
            return false;
        }

        private void SortBy(string field)
        {
            if (_sortField == field)
            {
                _sortAscending = !_sortAscending;
            }
            else
            {
                _sortField = field;
                _sortAscending = false;
            }
            ApplySort();
        }

        private void ApplySort()
        {
            ResultsView.SortDescriptions.Clear();
            ListSortDirection direction = _sortAscending ? ListSortDirection.Ascending : ListSortDirection.Descending;

            if (_sortField == "date")
            {
                ResultsView.SortDescriptions.Add(new SortDescription("Date", direction));
            }
            else
            {
                ResultsView.SortDescriptions.Add(new SortDescription("Score", direction));
            }

            if (_sortField == "date")
            {
                DateSortLabel = _sortAscending ? "По дате ▲" : "По дате ▼";
                ScoreSortLabel = "По баллу";
            }
            else
            {
                DateSortLabel = "По дате";
                ScoreSortLabel = _sortAscending ? "По баллу ▲" : "По баллу ▼";
            }
        }

        private void RefreshOverview()
        {
            var rows = new List<ResultRow>();
            foreach (var row in Results)
            {
                if (ReportId != null && row.RunId == ReportId) rows.Add(row);
            }
            using var db = new AppDbContext(_server.DbPath);
            History = RunReport.Build(db.Runs.ToList(), Results);
            if (ReportId.HasValue && Report == null && Room == null)
            {
                ReportId = null;
                RefreshRoom(true);
            }
            OnPropertyChanged(nameof(History));
            OnPropertyChanged(nameof(ShownHistory));
            OnPropertyChanged(nameof(NoHistory));
            Overview = new Dashboard(rows);
            OnPropertyChanged(nameof(Overview));
        }

        private void RefreshStats()
        {
            if (Room == null || ReportId.HasValue) RefreshOverview();
            if (ReportId.HasValue) RefreshRoom(true);
            RefreshFilteredStats();
        }

        private void RefreshFilteredStats()
        {
            List<ResultRow> visible = new List<ResultRow>();
            foreach (object item in ResultsView)
            {
                ResultRow? row = item as ResultRow;
                if (row != null)
                {
                    visible.Add(row);
                }
            }

            if (Results.Count == 0)
            {
                EmptyText = "Пока никто не сдал";
            }
            else if (visible.Count == 0)
            {
                EmptyText = "Ничего не найдено";
            }
            else
            {
                EmptyText = "";
            }

            if (visible.Count == 0)
            {
                TotalValue = "0";
                AverageValue = "—";
                BestValue = "—";
                WorstValue = "—";
                return;
            }

            double sum = 0;
            double best = visible[0].Score;
            double worst = visible[0].Score;
            for (int i = 0; i < visible.Count; i++)
            {
                double score = visible[i].Score;
                sum += score;
                if (score > best)
                {
                    best = score;
                }
                if (score < worst)
                {
                    worst = score;
                }
            }

            TotalValue = visible.Count.ToString();
            AverageValue = (sum / visible.Count).ToString("0.#") + "%";
            BestValue = best.ToString("0.#") + "%";
            WorstValue = worst.ToString("0.#") + "%";
        }

        public void ExportResultsToFile(List<string> groups)
        {
            if (groups == null || groups.Count == 0)
            {
                return;
            }

            SaveFileDialog dialog = new SaveFileDialog();
            dialog.Filter = "Excel (*.xlsx)|*.xlsx";
            dialog.FileName = "results.xlsx";
            if (dialog.ShowDialog() != true)
            {
                return;
            }

            List<TestResult> list = new List<TestResult>();
            using (AppDbContext db = new AppDbContext(_server.DbPath))
            {
                foreach (ResultEntity entity in db.Results)
                {
                    bool include = false;
                    for (int g = 0; g < groups.Count; g++)
                    {
                        if (entity.Group == groups[g])
                        {
                            include = true;
                            break;
                        }
                    }
                    if (!include)
                    {
                        continue;
                    }

                    TestResult result = new TestResult();
                    result.StudentName = entity.StudentName;
                    result.Group = entity.Group;
                    result.TestName = entity.TestName;
                    result.Date = entity.Date;
                    result.Score = entity.Score;
                    result.CorrectAnswers = entity.CorrectAnswers;
                    result.TotalQuestions = entity.TotalQuestions;
                    list.Add(result);
                }
            }

            if (list.Count == 0)
            {
                SkillChecker.Desktop.NoticeWindow.Present("Нет результатов для экспорта", "SkillChecker", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            byte[] bytes = ExcelExportService.BuildExcel(list);
            File.WriteAllBytes(dialog.FileName, bytes);
            SkillChecker.Desktop.NoticeWindow.Present("Сохранено: " + dialog.FileName, "SkillChecker", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ClearResults()
        {
            if (Room != null || Allowed.Count > 0)
            {
                SkillChecker.Desktop.NoticeWindow.Present("Сначала закройте текущее тестирование или самостоятельный доступ.",
                    "SkillChecker", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            MessageBoxResult answer = SkillChecker.Desktop.NoticeWindow.Present("Удалить все результаты и историю тестирований? Действие необратимо.", "SkillChecker", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            string folder = _server.ResultsFolderPath;
            if (Directory.Exists(folder))
            {
                string[] files = Directory.GetFiles(folder, "*.json");
                for (int i = 0; i < files.Length; i++)
                {
                    File.Delete(files[i]);
                }
            }

            using (AppDbContext db = new AppDbContext(_server.DbPath))
            {
                List<ResultEntity> entities = new List<ResultEntity>();
                foreach (ResultEntity entity in db.Results)
                {
                    entities.Add(entity);
                }
                db.Runs.RemoveRange(db.Runs);
                db.Results.RemoveRange(entities);
                db.SaveChanges();
            }

            Results.Clear();
            OpenHistory(null);
            RefreshStats();
        }

        private void DeleteTest(TestInfo test)
        {
            MessageBoxResult answer = SkillChecker.Desktop.NoticeWindow.Present("Удалить тест «" + test.Name + "»?", "SkillChecker", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            string filePath = Path.Combine(_server.TestsFolderPath, test.Name + ".json");
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
            _server.RemoveTestSettings(test.Name);
            _server.LoadAllTests();
            LoadTests();
        }

        private void DuplicateTest(TestInfo test)
        {
            string source = Path.Combine(_server.TestsFolderPath, test.Name + ".json");
            if (!File.Exists(source))
            {
                return;
            }

            string newName = test.Name + "_copy";
            int counter = 2;
            while (File.Exists(Path.Combine(_server.TestsFolderPath, newName + ".json")))
            {
                newName = test.Name + "_copy" + counter;
                counter++;
            }

            if (!TestNameRules.IsValid(newName))
            {
                SkillChecker.Desktop.NoticeWindow.Present("Сократите название теста перед копированием.",
                    "Копирование", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            File.Copy(source, Path.Combine(_server.TestsFolderPath, newName + ".json"));
            _server.LoadAllTests();
            LoadTests();
        }

        private void ImportTest()
        {
            OpenFileDialog dialog = new OpenFileDialog();
            dialog.Filter = "JSON (*.json)|*.json";
            if (dialog.ShowDialog() != true)
            {
                return;
            }

            try
            {
                var document = TestDocument.Parse(File.ReadAllText(dialog.FileName, Encoding.UTF8));
                string name = string.IsNullOrWhiteSpace(document.Name) ?
                    Path.GetFileNameWithoutExtension(dialog.FileName) : document.Name.Trim();
                if (!TestNameRules.IsValid(name))
                    throw new InvalidDataException("Недопустимое название теста.");
                string target = Path.Combine(_server.TestsFolderPath, name + ".json");
                if (File.Exists(target) && SkillChecker.Desktop.NoticeWindow.Present(
                    $"Заменить тест «{name}»?", "Импорт", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;
                var options = new JsonSerializerOptions { WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
                File.WriteAllText(target, JsonSerializer.Serialize(document.Questions, options), Encoding.UTF8);
                if (document.Settings is TestSettings defaults)
                    _server.SaveTestSettings(name, defaults.StartTime, defaults.TimeMinutes, defaults.Visible);
                _server.LoadAllTests();
                LoadTests();
            }
            catch (Exception ex)
            {
                SkillChecker.Desktop.NoticeWindow.Present("Не удалось импортировать тест. " + ex.Message,
                    "Импорт", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        protected void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
