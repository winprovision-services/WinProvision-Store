using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;

namespace WinProvision.Contracts.Providers;

/// <summary>Hosts das URLs do instalador na versão instalada e na nova, quando não têm nenhum host em comum.</summary>
public sealed record InstallerHostChange(IReadOnlyList<string> OldHosts, IReadOnlyList<string> NewHosts)
{
    /// <summary>Texto para dica e aviso: de onde o instalador vinha e de onde passa a vir.</summary>
    public string Describe() =>
        $"O endereço do instalador mudou desde a versão instalada.\nAntes: {string.Join(", ", OldHosts)}\nAgora: {string.Join(", ", NewHosts)}\n\n"
        + "Em geral é inofensivo (o fabricante mudou a hospedagem), mas também pode indicar um manifesto adulterado. "
        + "Confira a nova origem antes de atualizar.";
}

/// <summary>
/// Optional capability: detects that the installer of an upgrade is hosted somewhere other than the installed version.
/// <see cref="OperationResult{T}.Value"/> is <c>null</c> when nothing changed or when the manifests cannot tell.
/// </summary>
public interface IPackageInstallerHostProvider
{
    Task<OperationResult<InstallerHostChange?>> CheckInstallerHostChangeAsync(
        PackageIdentity identity,
        string installedVersion,
        string newVersion,
        CancellationToken cancellationToken = default);
}

public static class InstallerHosts
{
    /// <summary>Extrai os hosts (sem repetir, sem diferenciar maiúsculas) de URLs absolutas http/https.</summary>
    public static IReadOnlyList<string> FromUrls(IEnumerable<string?> urls) =>
        [.. urls
            .Select(url => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri.Host : null)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Só há mudança quando os dois conjuntos são totalmente distintos: se ao menos um host se repete, o fabricante
    /// não trocou de hospedagem (espelhos e arquiteturas entram e saem sem alerta). Conjunto vazio não decide.
    /// </summary>
    public static InstallerHostChange? Compare(IReadOnlyList<string> oldHosts, IReadOnlyList<string> newHosts) =>
        oldHosts.Count == 0 || newHosts.Count == 0 || oldHosts.Intersect(newHosts, StringComparer.OrdinalIgnoreCase).Any()
            ? null
            : new InstallerHostChange(oldHosts, newHosts);
}
