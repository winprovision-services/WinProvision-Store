using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Providers.Chocolatey.Interop;

namespace WinProvision.Providers.Chocolatey.Inventory;

/// <summary>
/// Chocolatey inventory specialist: installed packages (<c>choco list -r</c>) and available upgrades (<c>choco outdated -r</c>).
/// Read-only. It never references Catalog or Installer.
/// </summary>
public sealed class ChocolateyInventory
{
    private readonly ChocolateyClient _client;

    public ChocolateyInventory(ChocolateyClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    /// <summary>Packages installed on the machine, as <c>choco list -r</c> reports them.</summary>
    public async Task<OperationResult<IReadOnlyList<InstalledPackage>>> ListInstalledAsync(CancellationToken cancellationToken = default)
    {
        var run = await _client.RunChocoAsync(["list", "-r", "--no-progress"], null, cancellationToken).ConfigureAwait(false);
        if (run.Value is null)
            return OperationResults.Fail<IReadOnlyList<InstalledPackage>>(run.ErrorCode, run.Message ?? "Falha ao listar instalados.", run.NativeExitCode);
        if (!run.Value.ListingSucceeded)
            return run.Value.FailureFor<IReadOnlyList<InstalledPackage>>("list");

        return OperationResults.Ok(ChocolateyInventoryParser.ParseList(run.Value.StandardOutput));
    }

    /// <summary>Installed packages with a newer version available, as <c>choco outdated -r</c> reports them.</summary>
    public async Task<OperationResult<IReadOnlyList<InstalledPackage>>> ListUpgradesAsync(CancellationToken cancellationToken = default)
    {
        var run = await _client.RunChocoAsync(["outdated", "-r", "--no-progress"], null, cancellationToken).ConfigureAwait(false);
        if (run.Value is null)
            return OperationResults.Fail<IReadOnlyList<InstalledPackage>>(run.ErrorCode, run.Message ?? "Falha ao listar atualizações.", run.NativeExitCode);
        if (!run.Value.ListingSucceeded)
            return run.Value.FailureFor<IReadOnlyList<InstalledPackage>>("outdated");

        return OperationResults.Ok(ChocolateyInventoryParser.ParseOutdated(run.Value.StandardOutput));
    }
}

/// <summary>Pure parsers for <c>choco -r</c> output (pipe-separated, no header, no colours). No I/O.</summary>
public static class ChocolateyInventoryParser
{
    /// <summary><c>list -r</c> prints <c>name|version</c> per line.</summary>
    public static IReadOnlyList<InstalledPackage> ParseList(string output)
    {
        var packages = new List<InstalledPackage>();
        foreach (var parts in SplitLines(output))
        {
            if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1]))
                continue;

            var name = parts[0].Trim();
            packages.Add(new InstalledPackage(
                new PackageIdentity(ChocolateyIdentity.ProviderId, name),
                name,
                parts[1].Trim()));
        }

        return packages;
    }

    /// <summary><c>outdated -r</c> prints <c>name|current|available|pinned</c> per line; the pinned flag is informative only.</summary>
    public static IReadOnlyList<InstalledPackage> ParseOutdated(string output)
    {
        var upgrades = new List<InstalledPackage>();
        foreach (var parts in SplitLines(output))
        {
            if (parts.Length < 3 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[2]))
                continue;

            var name = parts[0].Trim();
            upgrades.Add(new InstalledPackage(
                new PackageIdentity(ChocolateyIdentity.ProviderId, name),
                name,
                parts[1].Trim(),
                parts[2].Trim()));
        }

        return upgrades;
    }

    private static IEnumerable<string[]> SplitLines(string output)
    {
        foreach (var line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            yield return line.Split('|');
    }
}
