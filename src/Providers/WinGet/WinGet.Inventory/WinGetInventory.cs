using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Core.Storage;
using WinProvision.Engine.Base.Parsing;
using WinProvision.Providers.WinGet.Interop;

namespace WinProvision.Providers.WinGet.Inventory;

/// <summary>A pinned package as reported by <c>winget pin list</c>.</summary>
public sealed record WinGetPin(string PackageId, string Name, string? Version);

/// <summary>An installed package together with the folder it lives in, when it could be resolved.</summary>
public sealed record WinGetInstalledPackage(InstalledPackage Package, string? InstallLocation);

/// <summary>
/// WinGet inventory specialist: installed packages, available upgrades and pins. Read-only.
/// Cross-references installed packages with the Add/Remove Programs registry through <see cref="ArpRegistryReader"/>.
/// It never references Catalog or Installer.
/// </summary>
public sealed class WinGetInventory
{
    private readonly WinGetClient _client;
    private readonly ArpRegistryReader? _arp;

    private readonly IInstallScopeProbe? _scopes;

    private readonly IInstallTechnologyProbe? _technology;

    public WinGetInventory(WinGetClient client, ArpRegistryReader? arp = null, IInstallScopeProbe? scopes = null,
        IInstallTechnologyProbe? technology = null)
    {
        _technology = technology ?? arp;
        _scopes = scopes ?? arp;
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _arp = arp;
    }

    /// <summary>Packages installed for the current user, as <c>winget list</c> reports them.</summary>
    public async Task<OperationResult<IReadOnlyList<InstalledPackage>>> ListInstalledAsync(CancellationToken cancellationToken = default)
    {
        var run = await _client.RunWinGetAsync(["list", "--disable-interactivity"], null, cancellationToken).ConfigureAwait(false);
        if (run.Value is null)
            return OperationResults.Fail<IReadOnlyList<InstalledPackage>>(run.ErrorCode, run.Message ?? "Falha ao listar instalados.", run.NativeExitCode);

        var command = run.Value;
        if (command.IsNoResults)
            return OperationResults.Ok<IReadOnlyList<InstalledPackage>>([]);
        if (!command.Succeeded)
            return command.FailureFor<IReadOnlyList<InstalledPackage>>("list");

        return OperationResults.Ok(WinGetInventoryParser.ParseInstalled(PositionalTableParser.Parse(command.StandardOutput)));
    }

    /// <summary>
    /// Installed packages that have a newer version available, as <c>winget upgrade</c> reports them.
    /// <paramref name="includeUnknown"/> adds <c>--include-unknown</c>, which also lists packages whose installed version is unknown.
    /// </summary>
    public async Task<OperationResult<IReadOnlyList<InstalledPackage>>> ListUpgradesAsync(
        bool includeUnknown = false,
        CancellationToken cancellationToken = default)
    {
        List<string> arguments = ["upgrade", "--disable-interactivity"];
        if (includeUnknown)
            arguments.Add("--include-unknown");

        var run = await _client.RunWinGetAsync(arguments, null, cancellationToken).ConfigureAwait(false);
        if (run.Value is null)
            return OperationResults.Fail<IReadOnlyList<InstalledPackage>>(run.ErrorCode, run.Message ?? "Falha ao listar atualizações.", run.NativeExitCode);

        var command = run.Value;
        if (command.IsNoResults)
            return OperationResults.Ok<IReadOnlyList<InstalledPackage>>([]);
        if (!command.Succeeded)
            return command.FailureFor<IReadOnlyList<InstalledPackage>>("upgrade");

        return OperationResults.Ok(WinGetInventoryParser.ParseUpgrades(PositionalTableParser.Parse(command.StandardOutput)));
    }

    /// <summary>Installed packages with their install folder resolved from ARP, when an ARP reader was provided.</summary>
    public async Task<OperationResult<IReadOnlyList<WinGetInstalledPackage>>> ListInstalledWithLocationAsync(CancellationToken cancellationToken = default)
    {
        var installed = await ListInstalledAsync(cancellationToken).ConfigureAwait(false);
        if (installed.Value is null)
            return OperationResults.Fail<IReadOnlyList<WinGetInstalledPackage>>(installed.ErrorCode, installed.Message ?? "Falha ao listar instalados.", installed.NativeExitCode);

        var located = installed.Value
            .Select(package => new WinGetInstalledPackage(package, ResolveInstallLocation(package)))
            .ToList();
        return OperationResults.Ok<IReadOnlyList<WinGetInstalledPackage>>(located);
    }

    /// <summary>Packages with a pin (<c>winget pin list</c>).</summary>
    public async Task<OperationResult<IReadOnlyList<WinGetPin>>> ListPinsAsync(CancellationToken cancellationToken = default)
    {
        var run = await _client.RunWinGetAsync(["pin", "list", "--disable-interactivity"], null, cancellationToken).ConfigureAwait(false);
        if (run.Value is null)
            return OperationResults.Fail<IReadOnlyList<WinGetPin>>(run.ErrorCode, run.Message ?? "Falha ao listar pins.", run.NativeExitCode);

        var command = run.Value;
        if (command.IsNoResults)
            return OperationResults.Ok<IReadOnlyList<WinGetPin>>([]);
        if (!command.Succeeded)
            return command.FailureFor<IReadOnlyList<WinGetPin>>("pin list");

        return OperationResults.Ok(WinGetInventoryParser.ParsePins(PositionalTableParser.Parse(command.StandardOutput)));
    }

    /// <summary>Whether the installed package belongs to all users. Unknown counts as no.</summary>
    public bool IsMachineWide(string packageId, string? displayName) =>
        _scopes?.IsMachineWide(packageId, displayName) ?? false;

    /// <summary>Se o pacote instalado não veio de um MSI. Sem como saber conta como não.</summary>
    public bool IsNonMsiInstall(InstalledPackage package) =>
        _technology?.IsNonMsiInstall(package.Name, package.InstalledVersion) ?? false;

    /// <summary>Install folder from ARP, when an ARP reader was provided.</summary>
    public string? ResolveInstallLocation(InstalledPackage package)
    {
        if (_arp is null)
            return null;

        var id = package.Identity.PackageId;
        if (id.StartsWith(@"ARP\", StringComparison.OrdinalIgnoreCase))
            return ArpRegistryReader.GetLocationFromEncodedId(id);

        return _arp.ResolveByName(package.Name, id);
    }
}

/// <summary>Pure table interpretation for WinGet inventory output. Columns are taken by position, so localized headers work.</summary>
public static class WinGetInventoryParser
{
    // Same provider id as WinGet.Catalog; not referenced directly because specialists never depend on each other.
    private const string ProviderId = "winget";

    /// <summary>
    /// <c>list</c> prints Name, Id, Version, [Available,] Source. The Available column only appears when an upgrade exists.
    /// </summary>
    public static IReadOnlyList<InstalledPackage> ParseInstalled(ParsedTable table)
    {
        bool hasAvailable = table.Headers.Count >= 5;
        int sourceIndex = hasAvailable ? 4 : 3;
        var packages = new List<InstalledPackage>(table.Rows.Count);

        foreach (var row in table.Rows)
        {
            if (row.Count < 3 || string.IsNullOrWhiteSpace(row[1]))
                continue; // footers such as "3 pacotes instalados" have no id cell

            var available = hasAvailable ? row[3] : null;
            var source = row.Count > sourceIndex ? row[sourceIndex] : null;
            packages.Add(new InstalledPackage(
                new PackageIdentity(ProviderId, row[1], string.IsNullOrWhiteSpace(source) ? null : source),
                row[0],
                FirstToken(row[2]),
                string.IsNullOrWhiteSpace(available) ? null : FirstToken(available)));
        }

        return packages;
    }

    /// <summary>
    /// <c>upgrade</c> prints Name, Id, Version, Available, Source. Only rows with an available version are upgrades.
    /// </summary>
    public static IReadOnlyList<InstalledPackage> ParseUpgrades(ParsedTable table)
    {
        if (table.Headers.Count < 5)
            return [];

        var upgrades = new List<InstalledPackage>(table.Rows.Count);
        foreach (var row in table.Rows)
        {
            if (row.Count < 5 || string.IsNullOrWhiteSpace(row[1]) || string.IsNullOrWhiteSpace(row[3]))
                continue;

            upgrades.Add(new InstalledPackage(
                new PackageIdentity(ProviderId, row[1], string.IsNullOrWhiteSpace(row[4]) ? null : row[4]),
                row[0],
                FirstToken(row[2]),
                FirstToken(row[3])));
        }

        return upgrades;
    }

    public static IReadOnlyList<WinGetPin> ParsePins(ParsedTable table)
    {
        var pins = new List<WinGetPin>(table.Rows.Count);
        foreach (var row in table.Rows)
        {
            if (row.Count < 2 || string.IsNullOrWhiteSpace(row[1]))
                continue;

            pins.Add(new WinGetPin(row[1], row[0], row.Count >= 3 && !string.IsNullOrWhiteSpace(row[2]) ? FirstToken(row[2]) : null));
        }

        return pins;
    }

    private static string FirstToken(string cell)
    {
        int space = cell.IndexOf(' ');
        return space < 0 ? cell : cell[..space];
    }
}
