using System.Collections.Concurrent;
using System.Net;

namespace WinProvision.Platform.LanDistribution;

/// <summary>Peer visto na LAN. <see cref="BaseUri"/> aponta para a API HTTP do peer.</summary>
public sealed record LanPeer(LanDeviceInfo Info, IPAddress Address, DateTimeOffset LastSeenUtc)
{
    public Uri BaseUri => LanProtocol.BuildBaseUri(Address, Info.Port, Info.Protocol);
}

/// <summary>Tabela de peers com expiração por TTL. Thread-safe; recebe o instante por parâmetro (testável).</summary>
public sealed class LanPeerRegistry(TimeSpan ttl)
{
    private readonly ConcurrentDictionary<string, LanPeer> _peers = new(StringComparer.Ordinal);

    public void Upsert(LanDeviceInfo validatedInfo, IPAddress address, DateTimeOffset seenUtc) =>
        _peers[validatedInfo.Fingerprint] = new LanPeer(validatedInfo, address, seenUtc);

    /// <summary>Peers ainda válidos em <paramref name="nowUtc"/>, ordenados por alias. Remove os expirados.</summary>
    public IReadOnlyList<LanPeer> Snapshot(DateTimeOffset nowUtc)
    {
        foreach (var pair in _peers)
        {
            if (nowUtc - pair.Value.LastSeenUtc > ttl)
                _peers.TryRemove(new KeyValuePair<string, LanPeer>(pair.Key, pair.Value));
        }

        return _peers.Values.OrderBy(peer => peer.Info.Alias, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}
