using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Windows;
using SkillChecker.Commands;
using SkillChecker.Common.Protocol;
using SkillChecker.Services;

namespace SkillChecker.ViewModels
{
    public partial class MainViewModel
    {
        private CancellationTokenSource? _search;
        private bool _manual;
        private bool _ready;
        private string _discoveryStatus = "";
        private DiscoveredServer? _selectedServer;

        public RelayCommand SearchCommand { get; }
        public RelayCommand ManualCommand { get; }
        public List<DiscoveredServer> Servers { get; private set; } = new();
        public Visibility ManualVisibility => _manual ? Visibility.Visible : Visibility.Collapsed;
        public Visibility ListVisibility => !_manual && Servers.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        public string ConnectLabel => _ready ? "К тестам  →" : "Подключиться  →";
        public string DiscoveryStatus
        {
            get => _discoveryStatus;
            private set { _discoveryStatus = value; OnPropertyChanged(); }
        }

        public DiscoveredServer? SelectedServer
        {
            get => _selectedServer;
            set
            {
                if (_selectedServer == value) return;
                _selectedServer = value;
                OnPropertyChanged();
                if (value != null && !_manual)
                    DiscoveryStatus = "Сервер преподавателя";
            }
        }

        private void ResetDiscovery()
        {
            _search?.Cancel();
            _search = null;
            if (_ready) _clientService.Disconnect();
            _ready = false;
            OnPropertyChanged(nameof(ConnectLabel));
            ConnectionNotice = "";
            StatusMessage = "";
        }

        private void SetServers(List<DiscoveredServer> servers, bool manual)
        {
            _manual = manual;
            Servers = servers;
            SelectedServer = null;
            OnPropertyChanged(nameof(Servers));
            OnPropertyChanged(nameof(ListVisibility));
            OnPropertyChanged(nameof(ManualVisibility));
            if (servers.Count == 1) SelectedServer = servers[0];
        }

        private void UseManualAddress()
        {
            if (Busy || IsConnected) return;
            ResetDiscovery();
            SetServers(new(), true);
            DiscoveryStatus = "Уточните адрес у преподавателя";
        }

        public async Task SearchAsync()
        {
            if (Busy || IsConnected || _search != null) return;
            ResetDiscovery();
            SetServers(new(), false);
            DiscoveryStatus = "Ищем преподавателя в локальной сети…";
            using var search = new CancellationTokenSource();
            _search = search;
            try
            {
                var servers = await ServerDiscovery.FindAsync(ServerDiscovery.LocalDestinations(), search.Token);
                if (search.IsCancellationRequested) return;
                SetServers(servers, servers.Count == 0);
                if (servers.Count == 0)
                    DiscoveryStatus = "Сервер не найден. Введите адрес вручную";
                else if (servers.Count > 1)
                    DiscoveryStatus = "Выберите сервер преподавателя";
                else if (ClientService.HasSavedCertificate(servers[0]))
                    await ConnectTrustedAsync(servers[0], search.Token);
            }
            catch (OperationCanceledException) when (search.IsCancellationRequested) { }
            catch (Exception ex) when (ex is SocketException or NetworkInformationException)
            {
                if (search.IsCancellationRequested) return;
                SetServers(new(), true);
                DiscoveryStatus = "Поиск недоступен. Введите адрес вручную";
            }
            finally
            {
                if (_search == search) _search = null;
            }
        }

        private async Task ConnectTrustedAsync(DiscoveredServer server, CancellationToken token)
        {
            Busy = true;
            DiscoveryStatus = "Подключаемся к преподавателю…";
            try
            {
                await _clientService.ConnectAsync(server.Host, server.Port, (_, _) => false);
                if (token.IsCancellationRequested) return;
                _ready = true;
                OnPropertyChanged(nameof(ConnectLabel));
                DiscoveryStatus = "Подключено к преподавателю";
            }
            catch (Exception)
            {
                _clientService.Disconnect();
                DiscoveryStatus = "Проверьте сервер и нажмите «Подключиться»";
            }
            finally
            {
                Busy = false;
            }
        }
    }
}
