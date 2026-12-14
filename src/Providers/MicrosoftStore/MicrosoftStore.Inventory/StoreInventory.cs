// Parsers de "store installed" e "store updates" derivados de UniGetUI.PackageEngine.Managers.MicrosoftStore/MicrosoftStoreOutput.cs (ParseInstalled, ParseUpdates).
// Copyright (c) 2025 Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI/blob/main/LICENSE
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Engine.Base.Parsing;
using WinProvision.Providers.MicrosoftStore.Interop;

namespace WinProvision.Providers.MicrosoftStore.Inventory;

/// <summary>
/// Microsoft Store inventory specialist: <c>store installed</c> and <c>store updates</c>, plus the local AppX index used
/// to recover product IDs. Read-only. It never references Catalog, Bootstrap or Installer.
/// </summary>
public sealed class StoreInventory
{
    private const string UnknownVersion = "Unknown";

    private readonly StoreClient _client;
    private readonly StoreIdentityMap _identities;
    private readonly InstalledAppxIndex _appx;

    public StoreInventory(StoreClient client, StoreIdentityMap identities, InstalledAppxIndex appx)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _identities = identities ?? throw new ArgumentNullException(nameof(identities));
        _appx = appx ?? throw new ArgumentNullException(nameof(appx));
    }

    /// <summary>Apps installed for the current user, as <c>store installed</c> reports them.</summary>
    public async Task<OperationResult<IReadOnlyList<InstalledPackage>>> ListInstalledAsync(CancellationToken cancellationToken = default)
    {
        var run = await _client.RunStoreAsync(["installed"], null, cancellationToken).ConfigureAwait(false);
        if (run.Value is null)
            return OperationResults.Fail<IReadOnlyList<InstalledPackage>>(run.ErrorCode, run.Message ?? "Falha ao listar apps instalados.", run.NativeExitCode);

        var command = run.Value;
        if (command.ErrorLine is { } error)
            return OperationResults.Fail<IReadOnlyList<InstalledPackage>>(OperationErrorCode.CatalogError, error);
        if (!command.Succeeded)
            return command.FailureFor<IReadOnlyList<InstalledPackage>>("installed");

        var packages = StoreInventoryParser.ParseInstalled(command.StandardOutput)
            .Select(row => new InstalledPackage(
                new PackageIdentity(StoreIdentity.ProviderId, ResolvePackageId(row.Name, row.Id, row.Version)),
                row.Name,
                row.Version.Length == 0 ? UnknownVersion : row.Version,
                null,
                PackageScope.User))
            .ToArray();

        return OperationResults.Ok<IReadOnlyList<InstalledPackage>>(packages);
    }

    /// <summary>Apps with a Store update available, as <c>store updates</c> reports them. "No updates found." is an empty result.</summary>
    public async Task<OperationResult<IReadOnlyList<InstalledPackage>>> ListUpgradesAsync(CancellationToken cancellationToken = default)
    {
        var run = await _client.RunStoreAsync(["updates"], null, cancellationToken).ConfigureAwait(false);
        if (run.Value is null)
            return OperationResults.Fail<IReadOnlyList<InstalledPackage>>(run.ErrorCode, run.Message ?? "Falha ao listar atualizações da Store.", run.NativeExitCode);

        var command = run.Value;
        if (command.ErrorLine is { } error)
            return OperationResults.Fail<IReadOnlyList<InstalledPackage>>(OperationErrorCode.CatalogError, error);
        if (!command.Succeeded)
            return command.FailureFor<IReadOnlyList<InstalledPackage>>("updates");

        var packages = StoreInventoryParser.ParseUpdates(command.StandardOutput)
            .Select(row => new InstalledPackage(
                new PackageIdentity(StoreIdentity.ProviderId, ResolvePackageId(row.Name, row.UpdateId ?? string.Empty, row.CurrentVersion)),
                row.Name,
                row.CurrentVersion ?? UnknownVersion,
                row.NewVersion,
                PackageScope.User))
            .ToArray();

        return OperationResults.Ok<IReadOnlyList<InstalledPackage>>(packages);
    }

    /// <summary>
    /// Chooses the best stable ID for an app: its product ID when the row carries one, else the product ID learned for
    /// its package family, else the family name, else the display name.
    /// </summary>
    private string ResolvePackageId(string name, string explicitId, string? versionHint)
    {
        if (StoreIdentity.IsProductId(explicitId))
            return explicitId.ToUpperInvariant();

        string[] families = StoreIdentity.IsPackageFamilyName(explicitId) ? [explicitId] : [];
        var package = _appx.Find(families, name, versionHint);
        string? family = package?.FamilyName ?? (families.Length > 0 ? families[0] : null);

        if (_identities.ProductIdForFamily(family) is { } productId)
            return productId;
        if (family is { Length: > 0 })
            return family;

        return explicitId.Length > 0 ? explicitId : name;
    }
}

/// <summary>An installed-app row from <c>store installed</c>. <see cref="Id"/> is empty because the Store prints no ID column.</summary>
public sealed record StoreInstalledRow(string Name, string Id, string Publisher, string Version, string Date);

/// <summary>An update row from <c>store updates</c>.</summary>
public sealed record StoreUpdateRow(string Name, string? UpdateId, string? CurrentVersion, string? NewVersion);

/// <summary>Pure table interpretation for <c>store.exe</c> inventory output. Columns are taken by header name, so localized headers work.</summary>
public static class StoreInventoryParser
{
    public static IReadOnlyList<StoreInstalledRow> ParseInstalled(string output)
    {
        var table = BoxDrawingTableParser.Parse(
            output.Split('\n'),
            static headers => BoxDrawingTableParser.FindAnchorColumns(
                headers, "product id", "update id", "pfn", "id", "version", "date"));
        if (table is null)
            return [];

        int nameIndex = BoxDrawingTableParser.FindColumn(table.Headers, "name", "app", "title");
        int idIndex = BoxDrawingTableParser.FindColumn(table.Headers, "product id", "update id", "package id", "pfn", "id");
        int publisherIndex = BoxDrawingTableParser.FindColumn(table.Headers, "publisher", "developer");
        int versionIndex = BoxDrawingTableParser.FindColumn(table.Headers, "version", "installed version", "current version");
        int dateIndex = BoxDrawingTableParser.FindColumn(table.Headers, "date", "install date", "updated");
        if (nameIndex < 0)
            return [];

        var rows = new List<StoreInstalledRow>(table.Rows.Count);
        foreach (var row in table.Rows)
        {
            var name = BoxDrawingTableParser.Cell(row, nameIndex);
            if (name.Length == 0)
                continue;

            rows.Add(new StoreInstalledRow(
                name,
                BoxDrawingTableParser.Cell(row, idIndex),
                BoxDrawingTableParser.Cell(row, publisherIndex),
                BoxDrawingTableParser.Cell(row, versionIndex),
                BoxDrawingTableParser.Cell(row, dateIndex)));
        }

        return rows;
    }

    public static IReadOnlyList<StoreUpdateRow> ParseUpdates(string output)
    {
        var table = BoxDrawingTableParser.Parse(
            output.Split('\n'),
            static headers => BoxDrawingTableParser.FindAnchorColumns(
                headers,
                "update id", "product id", "package id", "pfn", "id",
                "current version", "installed version", "new version", "available version", "available", "version", "date"));
        if (table is null)
            return [];

        int nameIndex = BoxDrawingTableParser.FindColumn(table.Headers, "name", "app", "title");
        int idIndex = BoxDrawingTableParser.FindColumn(table.Headers, "update id", "product id", "package id", "pfn", "id");
        int currentIndex = BoxDrawingTableParser.FindColumn(table.Headers, "current version", "installed version", "installed", "version");
        int newIndex = BoxDrawingTableParser.FindColumn(table.Headers, "new version", "available version", "available", "latest version", "update version");
        if (nameIndex < 0 && idIndex < 0)
            return [];

        var rows = new List<StoreUpdateRow>(table.Rows.Count);
        foreach (var row in table.Rows)
        {
            var name = BoxDrawingTableParser.Cell(row, nameIndex);
            var id = BoxDrawingTableParser.Cell(row, idIndex);
            if (name.Length == 0 && id.Length == 0)
                continue;

            rows.Add(new StoreUpdateRow(
                name.Length > 0 ? name : id,
                id.Length > 0 ? id : null,
                Optional(BoxDrawingTableParser.Cell(row, currentIndex)),
                Optional(BoxDrawingTableParser.Cell(row, newIndex))));
        }

        return rows;
    }

    private static string? Optional(string value) => value.Length == 0 ? null : value;
}
