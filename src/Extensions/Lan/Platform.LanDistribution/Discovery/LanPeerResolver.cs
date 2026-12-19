using System.Globalization;
using System.Net;
using System.Net.Sockets;
using WinProvision.Contracts.Operations;

namespace WinProvision.Platform.LanDistribution;

/// <summary>
/// Converte o alvo informado em URL base. Endereço direto (URL, IP[:porta]) tem prioridade; a busca na rede só entra
/// para descobrir o esquema de um IP desconhecido ou para achar um alias. Por último, DNS.
/// </summary>
internal sealed class LanPeerResolver(LanPeerRegistry registry, ILanPeerScanner scanner)
{
    public async Task<OperationResult<Uri>> ResolveAsync(string target, CancellationToken ct)
    {
        var text = target.Trim();
        if (Uri.TryCreate(text, UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps))
            return OperationResults.Ok(new Uri(url.GetLeftPart(UriPartial.Authority) + "/"));

        var (host, port) = SplitHostAndPort(text);
        if (IPAddress.TryParse(host, out var address))
            return OperationResults.Ok(await ResolveAddressAsync(address, port, ct).ConfigureAwait(false));

        var discovered = await scanner.ScanAsync(ct).ConfigureAwait(false);
        if (!discovered.IsSuccess || discovered.Value is null)
            return OperationResults.Fail<Uri>(discovered.ErrorCode, discovered.Message ?? "descoberta LAN falhou.");

        var byAlias = discovered.Value.Where(peer => string.Equals(peer.Info.Alias, host, StringComparison.OrdinalIgnoreCase)).ToList();
        if (byAlias.Count > 1)
            return OperationResults.Fail<Uri>(OperationErrorCode.InvalidArgument, $"mais de um peer se chama '{host}'. Use o IP.");
        if (byAlias.Count == 1)
            return OperationResults.Ok(byAlias[0].BaseUri);

        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, ct).ConfigureAwait(false);
            var ipv4 = addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? addresses.FirstOrDefault();
            if (ipv4 is not null)
                return OperationResults.Ok(LanProtocol.BuildBaseUri(ipv4, port));
        }
        catch (SocketException)
        {
            // Sem resolução DNS: cai na mensagem abaixo.
        }

        return OperationResults.Fail<Uri>(OperationErrorCode.NetworkUnavailable, $"peer '{host}' não encontrado na LAN nem por IP/DNS.");
    }

    /// <summary>O peer conhecido diz se fala HTTP ou HTTPS; se expirou, uma busca o atualiza. Sem resposta, HTTP.</summary>
    private async Task<Uri> ResolveAddressAsync(IPAddress address, int port, CancellationToken ct)
    {
        var known = FindKnown(address, port);
        if (known is null)
        {
            await scanner.ScanAsync(ct).ConfigureAwait(false);
            known = FindKnown(address, port);
        }

        return known?.BaseUri ?? LanProtocol.BuildBaseUri(address, port);
    }

    private LanPeer? FindKnown(IPAddress address, int port) =>
        registry.Snapshot(DateTimeOffset.UtcNow).FirstOrDefault(peer => peer.Address.Equals(address) && peer.Info.Port == port);

    private static (string Host, int Port) SplitHostAndPort(string text)
    {
        // [IPv6] ou [IPv6]:porta.
        if (text.StartsWith('[') && text.IndexOf(']') is var end && end > 0)
        {
            var rest = text[(end + 1)..];
            var bracketed = rest.StartsWith(':')
                && int.TryParse(rest[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var given)
                && given is >= 1 and <= 65535
                    ? given
                    : LanProtocol.DefaultPort;
            return (text[1..end], bracketed);
        }

        var colon = text.LastIndexOf(':');
        if (colon > 0 && text.IndexOf(':') == colon
            && int.TryParse(text[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var port)
            && port is >= 1 and <= 65535)
        {
            return (text[..colon], port);
        }

        return (text, LanProtocol.DefaultPort);
    }
}
