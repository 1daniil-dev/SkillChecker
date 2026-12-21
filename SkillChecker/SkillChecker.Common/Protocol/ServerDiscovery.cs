using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;

namespace SkillChecker.Common.Protocol
{
    public sealed record DiscoveredServer(Guid Id, string Name, string Host, int Port)
    {
        public string Label => $"{Name}   ·   {Host}:{Port}";
    }

    public static class ServerDiscovery
    {
        public const int Port = 9001;
        private const int MaxBytes = 512;
        private sealed record Query(string Service, int Version, Guid Nonce);
        private sealed record Offer(Query Query, Guid Id, string Name, int Port);

        private static bool Valid(Query? query) => query != null && query.Service == "SkillChecker" &&
            query.Version == ProtocolMessage.CurrentVersion && query.Nonce != Guid.Empty;

        public static async Task RespondAsync(UdpClient socket, int tcpPort, string name, CancellationToken token)
        {
            Guid instance = Guid.NewGuid();
            while (!token.IsCancellationRequested)
            {
                try
                {
                    var packet = await socket.ReceiveAsync(token).ConfigureAwait(false);
                    if (packet.Buffer.Length > MaxBytes) continue;
                    var query = JsonSerializer.Deserialize<Query>(packet.Buffer);
                    if (!Valid(query)) continue;
                    var reply = JsonSerializer.SerializeToUtf8Bytes(new Offer(query!, instance, name, tcpPort));
                    await socket.SendAsync(reply, packet.RemoteEndPoint, token).ConfigureAwait(false);
                }
                catch (JsonException) { }
                catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionReset) { }
            }
        }

        public static async Task<List<DiscoveredServer>> FindAsync(IEnumerable<IPEndPoint> destinations, CancellationToken token)
        {
            using var socket = new UdpClient(new IPEndPoint(IPAddress.Any, 0)) { EnableBroadcast = true };
            var query = new Query("SkillChecker", ProtocolMessage.CurrentVersion, Guid.NewGuid());
            byte[] request = JsonSerializer.SerializeToUtf8Bytes(query);
            var results = new Dictionary<Guid, DiscoveredServer>();
            foreach (var target in destinations)
            {
                try
                {
                    await socket.SendAsync(request, target, token).ConfigureAwait(false);
                }
                catch (SocketException) { }
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMilliseconds(1100));
            while (results.Count < 64)
            {
                try
                {
                    var packet = await socket.ReceiveAsync(timeout.Token).ConfigureAwait(false);
                    if (packet.Buffer.Length > MaxBytes) continue;
                    var offer = JsonSerializer.Deserialize<Offer>(packet.Buffer);
                    if (offer == null || offer.Query != query || offer.Id == Guid.Empty || offer.Port < 1 ||
                        offer.Port > 65535 || string.IsNullOrWhiteSpace(offer.Name) || offer.Name.Length > 63 ||
                        !offer.Name.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.')) continue;

                    var address = packet.RemoteEndPoint.Address;
                    if (!results.ContainsKey(offer.Id) || IPAddress.IsLoopback(address))
                        results[offer.Id] = new DiscoveredServer(offer.Id, offer.Name, address.ToString(), offer.Port);
                }
                catch (JsonException) { }
                catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionReset) { }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { break; }
            }
            token.ThrowIfCancellationRequested();
            return results.Values.OrderBy(server => server.Label).ToList();
        }

        public static IEnumerable<IPEndPoint> LocalDestinations()
        {
            yield return new IPEndPoint(IPAddress.Loopback, Port);
            var addresses = new HashSet<IPAddress>();
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up ||
                    adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    !adapter.Supports(NetworkInterfaceComponent.IPv4)) continue;
                foreach (var entry in adapter.GetIPProperties().UnicastAddresses)
                {
                    if (entry.Address.AddressFamily != AddressFamily.InterNetwork || entry.PrefixLength is < 1 or > 30)
                        continue;
                    byte[] address = entry.Address.GetAddressBytes();
                    byte[] mask = entry.IPv4Mask.GetAddressBytes();
                    for (int i = 0; i < address.Length; i++)
                        address[i] = (byte)(address[i] | ~mask[i]);
                    addresses.Add(new IPAddress(address));
                }
            }
            foreach (var address in addresses) yield return new IPEndPoint(address, Port);
        }
    }
}
