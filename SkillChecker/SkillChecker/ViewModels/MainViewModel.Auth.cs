using System.Windows;
using SkillChecker.Common.Protocol;
using SkillChecker.Common.Models;
using SkillChecker.Models;
using SkillChecker.Services;

namespace SkillChecker.ViewModels
{
    public partial class MainViewModel
    {
        private async void ExecuteConnect(object? parameter)
        {
            if (Busy) return;
            Busy = true;
            try
            {
                StatusMessage = "";
                IsNameError = string.IsNullOrWhiteSpace(StudentName);
                IsGroupError = string.IsNullOrWhiteSpace(StudentGroup);
                if (IsNameError || IsGroupError)
                {
                    StatusMessage = "Укажите ФИО и группу, чтобы подключиться.";
                    return;
                }

                string host;
                int port;
                if (_manual)
                {
                    if (!ValidateIpAndPort() || !int.TryParse(_serverPort, out port)) return;
                    host = System.Net.IPAddress.Parse(_serverIp.Trim()).ToString();
                }
                else if (SelectedServer != null)
                {
                    host = SelectedServer.Host;
                    port = SelectedServer.Port;
                }
                else
                {
                    StatusMessage = _search != null ? "Дождитесь окончания поиска." : "Выберите сервер преподавателя.";
                    return;
                }

                string? code = WithoutCode ? null : LessonCode.Replace(" ", "");
                if (code != null && (code.Length != 6 || !code.All(char.IsAsciiDigit)))
                {
                    StatusMessage = "Введите шесть цифр кода занятия.";
                    return;
                }
                _session = Guid.NewGuid();
                var progress = new StudentProgress(_session, StudentName, StudentGroup);
                if (!progress.IsValid())
                {
                    StatusMessage = "Укажите ФИО до 256 символов и группу до 128 символов.";
                    return;
                }
                var catalog = await _clientService.ConnectAsync(host, port, code);
                await _clientService.RegisterAsync(progress);
                ApplyCatalog(catalog);
                _progressTimer.Start();
                WithoutCode = false;
                IsConnected = true;
            }
            catch (Exception ex)
            {
                _clientService.Disconnect();
                ResetDiscovery();
                if (!_manual) DiscoveryStatus = "Сервер преподавателя";
                IsConnected = false;
                TestCountText = "";
                StatusMessage = "Ошибка подключения: " + ex.Message;
            }
            finally
            {
                Busy = false;
            }
        }

        private void ApplyCatalog(List<TestListing> entries)
        {
            var names = new List<string>();
            var schedule = new List<ScheduledTest>();
            foreach (var entry in entries)
            {
                names.Add(entry.Name);
                schedule.Add(new ScheduledTest
                {
                    Name = entry.Name,
                    TimeMinutes = entry.TimeMinutes,
                    ScheduledTime = entry.StartTime ?? DateTime.MinValue
                });
            }
            TestNames = names;
            ScheduledTests = schedule;
            BuildTestCards(names, schedule);
        }

        private bool ValidateIpAndPort()
        {
            string ip = _serverIp.Trim();
            if (ip.Length == 0)
            {
                StatusMessage = "Введите IP-адрес сервера";
                return false;
            }

            string[] octets = ip.Split('.');
            if (octets.Length != 4)
            {
                StatusMessage = "Неверный формат IP-адреса (например, 127.0.0.1)";
                return false;
            }

            for (int i = 0; i < octets.Length; i++)
            {
                if (!int.TryParse(octets[i], out int octet) || octet < 0 || octet > 255)
                {
                    StatusMessage = "Неверный IP-адрес: каждое число от 0 до 255";
                    return false;
                }
            }

            if (!int.TryParse(_serverPort, out int port) || port < 1 || port > 65535)
            {
                StatusMessage = "Неверный порт (должен быть от 1 до 65535)";
                return false;
            }

            return true;
        }

        private bool CanRefresh(object? parameter)
        {
            return _isConnected;
        }

        private void RefreshSchedule()
        {
            if (_run != null) { SyncRoom(); return; }
            if (IsConnected && !Busy && (AppState == AppState.Auth || AppState == AppState.Wait))
                ExecuteRefresh(null);
        }

        private async void ExecuteRefresh(object? parameter)
        {
            if (Busy) return;
            Busy = true;
            try
            {
                ApplyCatalog(await _clientService.GetTestsAsync());
                StatusMessage = "";
                if (AppState == AppState.Wait)
                {
                    var item = ScheduledTests.Find(entry => entry.Name == WaitTestName);
                    if (item == null)
                    {
                        _waitTimer.Stop();
                        AppState = AppState.Auth;
                        StatusMessage = "Преподаватель закрыл доступ к тесту.";
                    }
                    else if (item.ScheduledTime <= DateTime.Now)
                    {
                        WaitTimeText = "Тест доступен";
                        UpdateWaitCountdown(item.ScheduledTime);
                    }
                    else
                    {
                        ShowWaitScreen(item.Name, item.ScheduledTime, item.TimeMinutes);
                    }
                }
            }
            catch (Exception ex)
            {
                StatusMessage = "Ошибка обновления: " + ex.Message;
            }
            finally
            {
                Busy = false;
            }
        }

        private void BuildTestCards(List<string> tests, List<ScheduledTest> scheduled)
        {
            List<TestCardItem> cards = new List<TestCardItem>();
            int planned = 0;

            for (int i = 0; i < tests.Count; i++)
            {
                TestCardItem card = new TestCardItem();
                card.Name = tests[i];
                card.IsScheduled = false;
                card.ScheduleTime = "";
                card.TimeMinutes = 0;

                for (int j = 0; j < scheduled.Count; j++)
                {
                    if (scheduled[j].Name == tests[i])
                    {
                        card.TimeMinutes = scheduled[j].TimeMinutes;
                        if (scheduled[j].ScheduledTime > DateTime.Now)
                        {
                            card.IsScheduled = true;
                            planned++;
                            card.ScheduleTime = scheduled[j].ScheduledTime.ToString("HH:mm");
                        }
                        break;
                    }
                }

                cards.Add(card);
            }

            TestCards = cards;
            TestCountText = "Доступно сейчас: " + (cards.Count - planned) + "   ·   По расписанию: " + planned;
        }

        private bool CanStartTest(object? parameter)
        {
            return TestNames.Count > 0
                && !string.IsNullOrWhiteSpace(StudentName)
                && !string.IsNullOrWhiteSpace(StudentGroup)
                && !string.IsNullOrWhiteSpace(SelectedTestName);
        }

        private void ExecuteStartTest(object? parameter)
        {
            StartTestByName(_selectedTestName);
        }

        private void ExecuteSelectTestCard(object? parameter)
        {
            if (parameter != null)
            {
                string testName = parameter.ToString() ?? "";
                if (testName.Length > 0)
                {
                    if (string.IsNullOrWhiteSpace(StudentName) || string.IsNullOrWhiteSpace(StudentGroup))
                    {
                        IsNameError = string.IsNullOrWhiteSpace(StudentName);
                        IsGroupError = string.IsNullOrWhiteSpace(StudentGroup);
                        StatusMessage = "Введите ФИО и группу перед началом теста";
                        return;
                    }

                    IsNameError = false;
                    IsGroupError = false;

                    StatusMessage = "";
                    SelectedTestName = testName;

                    bool isScheduled = false;
                    for (int i = 0; i < _testCards.Count; i++)
                    {
                        if (_testCards[i].Name == testName && _testCards[i].IsScheduled)
                        {
                            isScheduled = true;
                            break;
                        }
                    }

                    if (isScheduled)
                    {
                        ScheduledTest? sched = null;
                        for (int i = 0; i < _scheduledTests.Count; i++)
                        {
                            if (_scheduledTests[i].Name == testName)
                            {
                                sched = _scheduledTests[i];
                                break;
                            }
                        }

                        if (sched != null && sched.ScheduledTime > DateTime.Now)
                        {
                            ShowWaitScreen(testName, sched.ScheduledTime, sched.TimeMinutes);
                            return;
                        }
                    }

                    StartTestByName(testName);
                }
            }
        }

        private void ExecuteRestart(object? parameter)
        {
            if (!Busy && ConfirmLeaving("Начать заново")) Restart();
        }

        private async void Restart()
        {
            await EndIndependentAttemptAsync();
            ClearSubmission();
            if (AppState == AppState.Wait && _run != null)
            {
                Busy = true;
                try { await _clientService.LeaveAsync(_run.Id); }
                catch (Exception) { }
                finally { Busy = false; }
            }
            _reviewReceipt = null;
            _awaitReview = false;
            _session = Guid.Empty;
            _run = null;
            _progressTimer.Stop();
            _clientService.Disconnect();
            ConnectionNotice = "";
            _waitTimer.Stop();
            _testTimer.Stop();
            _selectedAnswers = new List<List<int>>();
            _currentQuestionIndex = 0;
            SelectedOptionIndex = -1;
            CurrentMultipleSelected = new List<int>();
            SelectedTestName = "";
            TimerVisibility = Visibility.Collapsed;
            TimerText = "";
            IsConnected = false;
            TestCountText = "";
            StatusMessage = "";
            IsNameError = false;
            IsGroupError = false;
            AppState = AppState.Auth;
            _ = SearchAsync();
        }

        private void ExecuteExit(object? parameter)
        {
            Application.Current.MainWindow.Close();
        }
    }
}
