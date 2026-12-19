using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using WinProvision.Contracts.Operations;

namespace WinProvision.Platform.LanDistribution;

/// <summary>
/// Descoberta de peers: anúncio e escuta UDP multicast (<c>224.0.0.167:53317</c>) e sondagem HTTP explícita
/// (<see cref="ProbeAsync"/>) para redes que bloqueiam multicast.
/// </summary>
public sealed class LanPeerDiscovery(
    LanNodeIdentity identity,
    LanPeerRegistry registry,
    int port,
    TimeSpan? announceInterval = null,
    bool allowSeed = false,
    int? udpPort = null)
{
    /// <summary>Porta UDP do anúncio. <c>port</c> é a porta TCP anunciada, que pode ser outra.</summary>
    private readonly int _udpPort = udpPort ?? port;

    private readonly TimeSpan _announceInterval = announceInterval ?? TimeSpan.FromSeconds(5);

    /// <summary>Informações deste nó, usadas em anúncios e registros. <c>download</c> indica que ele serve seeds.</summary>
    public LanDeviceInfo Self => identity.ToInfo(port, download: allowSeed);

    /// <summary>Valida um datagrama de anúncio. Rejeita tamanho excessivo, JSON inválido e protocolo fora do suportado.</summary>
    public static OperationResult<LanDeviceInfo> ParseAnnouncement(ReadOnlySpan<byte> datagram)
    {
        if (datagram.IsEmpty || datagram.Length > LanProtocol.MaxAnnouncementBytes)
            return OperationResults.Fail<LanDeviceInfo>(OperationErrorCode.InvalidArgument, "anúncio LAN com tamanho inválido.");

        LanDeviceInfo? info;
        try
        {
            info = JsonSerializer.Deserialize(datagram, LanJsonContext.Default.LanDeviceInfo);
        }
        catch (JsonException)
        {
            return OperationResults.Fail<LanDeviceInfo>(OperationErrorCode.InvalidArgument, "anúncio LAN não é JSON válido.");
        }

        return LanProtocol.ValidatePeer(info);
    }

    /// <summary>Anuncia periodicamente e escuta anúncios de outros nós até <paramref name="ct"/> ser cancelado.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        using var udp = new UdpClient(AddressFamily.InterNetwork);
        udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        udp.Client.Bind(new IPEndPoint(IPAddress.Any, _udpPort));

        var group = IPAddress.Parse(LanProtocol.MulticastAddress);
        var senders = OpenSenders(udp, group);
        var target = new IPEndPoint(group, _udpPort);

        var announcer = AnnounceLoopAsync(senders, target, ct);
        var listener = ListenLoopAsync(udp, senders, target, ct);
        try
        {
            await Task.WhenAll(announcer, listener).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            foreach (var sender in senders)
            {
                if (sender != udp.Client)
                    sender.Dispose();
            }
        }
    }

    /// <summary>
    /// Entra no grupo em cada placa IPv4 ativa e devolve um socket de envio por placa: sem isso o Windows usa uma só,
    /// que pode ser um adaptador virtual. Nenhuma placa utilizável cai no padrão do sistema.
    /// </summary>
    private static List<Socket> OpenSenders(UdpClient udp, IPAddress group)
    {
        var addresses = NetworkInterface.GetAllNetworkInterfaces()
            .Where(nic => nic.OperationalStatus == OperationalStatus.Up && nic.SupportsMulticast
                && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
            .Select(unicast => unicast.Address)
            .Where(address => address.AddressFamily == AddressFamily.InterNetwork);

        var senders = new List<Socket>();
        foreach (var address in addresses)
        {
            var sender = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            try
            {
                udp.JoinMulticastGroup(group, address);
                sender.Bind(new IPEndPoint(address, 0));
                sender.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, address.GetAddressBytes());
                senders.Add(sender);
            }
            catch (SocketException)
            {
                sender.Dispose();
            }
        }

        if (senders.Count == 0)
        {
            udp.JoinMulticastGroup(group);
            senders.Add(udp.Client);
        }

        return senders;
    }

    /// <summary>Envia por todas as placas; a que falhar (cabo solto, VPN) não impede as demais.</summary>
    private static async Task SendAllAsync(List<Socket> senders, byte[] payload, IPEndPoint target, CancellationToken ct)
    {
        foreach (var sender in senders)
        {
            try
            {
                await sender.SendToAsync(payload, SocketFlags.None, target, ct).ConfigureAwait(false);
            }
            catch (SocketException)
            {
            }
        }
    }

    /// <summary>Sondagem HTTP explícita: registra este nó no peer e, se a resposta for válida, guarda o peer.</summary>
    public async Task<OperationResult<LanPeer>> ProbeAsync(LanTransferClient client, Uri peer, CancellationToken ct)
    {
        var response = await client.RegisterAsync(peer, Self, ct).ConfigureAwait(false);
        if (!response.IsSuccess || response.Value is null)
            return OperationResults.Fail<LanPeer>(response.ErrorCode, response.Message ?? "peer não respondeu ao registro.");

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(peer.DnsSafeHost, ct).ConfigureAwait(false);
        }
        catch (SocketException)
        {
            return OperationResults.Fail<LanPeer>(OperationErrorCode.NetworkUnavailable, "endereço do peer não resolvido.");
        }

        if (addresses.Length == 0)
            return OperationResults.Fail<LanPeer>(OperationErrorCode.NetworkUnavailable, "endereço do peer não resolvido.");

        var seen = DateTimeOffset.UtcNow;
        registry.Upsert(response.Value, addresses[0], seen);
        return OperationResults.Ok(new LanPeer(response.Value, addresses[0], seen), "peer registrado por HTTP.");
    }

    private async Task AnnounceLoopAsync(List<Socket> senders, IPEndPoint target, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_announceInterval);
        var payload = JsonSerializer.SerializeToUtf8Bytes(identity.ToInfo(port, download: allowSeed, announce: true), LanJsonContext.Default.LanDeviceInfo);
        do
        {
            await SendAllAsync(senders, payload, target, ct).ConfigureAwait(false);
        }
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false));
    }

    private async Task ListenLoopAsync(UdpClient udp, List<Socket> senders, IPEndPoint target, CancellationToken ct)
    {
        // announce=false: a resposta não gera outra resposta.
        var reply = JsonSerializer.SerializeToUtf8Bytes(identity.ToInfo(port, download: allowSeed, announce: false), LanJsonContext.Default.LanDeviceInfo);
        while (!ct.IsCancellationRequested)
        {
            var datagram = await udp.ReceiveAsync(ct).ConfigureAwait(false);
            var parsed = ParseAnnouncement(datagram.Buffer);
            if (!parsed.IsSuccess || parsed.Value is null)
                continue;

            // O próprio anúncio volta pelo loopback do multicast; ignorar.
            if (parsed.Value.Fingerprint == identity.Fingerprint)
                continue;

            registry.Upsert(parsed.Value, datagram.RemoteEndPoint.Address, DateTimeOffset.UtcNow);

            // Quem serve responde na hora: a janela de busca é menor que o intervalo entre anúncios.
            if (allowSeed && parsed.Value.Announce == true)
                await SendAllAsync(senders, reply, target, ct).ConfigureAwait(false);
        }
    }
}
