// Estado da coleção aberta. Porte adaptado de UniGetUI (PackageBundlesPage e PackageBundlesLoader)
// — Copyright (c) 2025 Martí Climent — MIT License. Ver THIRD-PARTY-NOTICES.md (BLOCO-43).
// A leitura e a escrita dos formatos ficam em BundleDocuments (Orchestration).
using System.Text.Json.Nodes;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Engine.Base.Bundles;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;
using WinProvision.Orchestration.Bundles;

namespace WinProvision.Gui.Features.Bundles;

/// <summary>Coleção lida de um arquivo, ainda não aceita pelo usuário.</summary>
public sealed record PendingBundle(PackageBundle Bundle, BundleSecurityReport Report);

public sealed class BundlesService(MultiProviderOrchestrator orchestrator)
{
    /// <summary>Limite de leitura de um bundle, para não carregar arquivos grandes na RAM.</summary>
    public const long MaxBundleBytes = 16 * 1024 * 1024;

    private const string IgnoreHashArgument = "--ignore-security-hash";

    // Item da coleção: a linha mostrada e o que vai para o arquivo.
    private sealed class Item(PackageRow row, JsonObject options, string? updates)
    {
        public PackageRow Row { get; } = row;
        public JsonObject Options { get; } = options;
        public string? Updates { get; } = updates;
        public bool Incompatible { get; init; }
        public string SourceText { get; init; } = "";
    }

    private readonly List<Item> _items = [];
    private bool _hasUnsavedChanges;

    public IReadOnlyList<PackageRow> Rows => _items.Select(item => item.Row).ToList();

    public bool HasUnsavedChanges
    {
        get => _hasUnsavedChanges;
        private set
        {
            _hasUnsavedChanges = value;
            UnsavedChangesStateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool HasChangesToLose => _items.Count > 0 && HasUnsavedChanges;

    public event EventHandler? UnsavedChangesStateChanged;

    public Task<OperationResult<PackageDetails>> GetDetailsAsync(PackageIdentity identity, CancellationToken cancellationToken) =>
        orchestrator.GetDetailsAsync(identity, cancellationToken);

    public Task<OperationResult> DownloadInstallerAsync(PackageIdentity identity, string directory, CancellationToken cancellationToken) =>
        orchestrator.DownloadInstallerAsync(identity, directory, cancellationToken);

    /// <summary>Inclui no backup as opções de instalação salvas de cada pacote, como no UniGetUI.</summary>
    public static PackageBundle AttachSavedOptions(PackageBundle bundle)
    {
        ArgumentNullException.ThrowIfNull(bundle);
        var entries = bundle.Entries.Select(entry =>
        {
            var row = new PackageRow(new PackageIdentity(entry.ProviderId, entry.PackageId, entry.Source),
                entry.Name ?? entry.PackageId, entry.Version ?? "");
            var options = ToJson(InstallOptionsStore.Load(row), []);
            return options.Count == 0 ? entry : entry with { InstallationOptions = options.ToJsonString() };
        }).ToList();
        return new PackageBundle(entries) { Incompatible = bundle.Incompatible };
    }

    /// <summary>Lê um arquivo sem alterar a coleção, com o relatório de segurança do que ele pede.</summary>
    public static OperationResult<PendingBundle> Read(ReadOnlyMemory<byte> utf8Json)
    {
        if (utf8Json.Length > MaxBundleBytes)
            return OperationResults.Fail<PendingBundle>(OperationErrorCode.InvalidArgument, "O arquivo de coleção excede 16 MB.");

        var parsed = BundleDocuments.Parse(utf8Json);
        if (!parsed.IsSuccess || parsed.Value is null)
            return OperationResults.Fail<PendingBundle>(parsed.ErrorCode, parsed.Message ?? "Não foi possível ler a coleção.");

        var reports = new List<BundleReportPackage>();
        var entries = parsed.Value.Entries.Select(entry =>
        {
            var options = ParseOptions(entry.InstallationOptions);
            var findings = BundleImportFilter.Apply(options);
            if (findings.Count > 0)
                reports.Add(new BundleReportPackage(entry.Name ?? entry.PackageId, entry.PackageId, entry.ProviderId, findings));
            return entry with { InstallationOptions = options.Count == 0 ? null : options.ToJsonString() };
        }).ToList();

        var bundle = new PackageBundle(entries) { Incompatible = parsed.Value.Incompatible };
        return OperationResults.Ok(new PendingBundle(bundle, new BundleSecurityReport(reports)));
    }

    /// <summary>Substitui a coleção pelo arquivo aceito; a coleção recém-aberta não tem alterações.</summary>
    public void Open(PendingBundle pending)
    {
        ArgumentNullException.ThrowIfNull(pending);
        _items.Clear();
        foreach (var entry in pending.Bundle.Entries)
        {
            var row = new PackageRow(new PackageIdentity(entry.ProviderId, entry.PackageId, entry.Source),
                entry.Name ?? entry.PackageId, entry.Version ?? "")
            {
                VersionPlaceholder = PackageRow.LatestVersion,
            };
            Append(new Item(row, ParseOptions(entry.InstallationOptions), entry.Updates));
        }

        foreach (var entry in pending.Bundle.Incompatible)
        {
            var source = entry.Source.Length == 0 ? "local" : entry.Source;
            var row = new PackageRow(new PackageIdentity(source, entry.PackageId), entry.Name, entry.Version)
            {
                State = PackageRowState.Incompatible,
            };
            Append(new Item(row, [], null) { Incompatible = true, SourceText = entry.Source });
        }

        HasUnsavedChanges = false;
    }

    /// <summary>Acrescenta pacotes de outras páginas, com as opções salvas de cada um.</summary>
    public void Add(IEnumerable<PackageRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var added = false;
        foreach (var source in rows)
        {
            var copy = new PackageRow(source.Identity, source.Name, source.Version)
            {
                VersionPlaceholder = PackageRow.LatestVersion,
            };
            // Programa só do registro do Windows não pode ser reinstalado: fica listado como incompatível.
            var local = copy.Identity.ProviderId == "winget" && copy.Identity.Source is null;
            var item = new Item(copy, ToJson(InstallOptionsStore.Load(copy), []), null)
            {
                Incompatible = local,
                SourceText = local ? "PC local" : "",
            };
            added |= Append(item);
        }

        if (added)
            HasUnsavedChanges = true;
    }

    public void Remove(IEnumerable<PackageRow> rows)
    {
        var keys = rows.Select(row => row.RowKey).ToHashSet(StringComparer.Ordinal);
        if (_items.RemoveAll(item => keys.Contains(item.Row.RowKey)) > 0)
            HasUnsavedChanges = true;
    }

    public void Clear()
    {
        _items.Clear();
        HasUnsavedChanges = false;
    }

    public PackageInstallOptions GetOptions(PackageRow row) => FromJson(Find(row)?.Options ?? []);

    public bool SkipsHashCheck(PackageRow row) => Find(row) is { } item && BundleImportFilter.Flag(item.Options, "SkipHashCheck");

    public void SetOptions(PackageRow row, PackageInstallOptions options)
    {
        if (Find(row) is not { } item)
            return;

        ToJson(options, item.Options);
        HasUnsavedChanges = true;
    }

    /// <summary>Gera o .ubundle da coleção, em ordem de identificador e nome, como o UniGetUI.</summary>
    public byte[] Serialize()
    {
        var ordered = _items
            .OrderBy(item => item.Row.Id, StringComparer.Ordinal)
            .ThenBy(item => item.Row.Name, StringComparer.Ordinal)
            .ToList();
        var bundle = new PackageBundle(ordered.Where(item => !item.Incompatible).Select(item => new BundleEntry(
            item.Row.Identity.ProviderId, item.Row.Id, item.Row.Name, item.Row.Version, item.Row.Identity.Source)
        {
            InstallationOptions = item.Options.Count == 0 ? null : item.Options.ToJsonString(),
            Updates = item.Updates,
        }).ToList())
        {
            Incompatible = ordered.Where(item => item.Incompatible)
                .Select(item => new IncompatibleBundleEntry(item.Row.Id, item.Row.Name, item.Row.Version, item.SourceText))
                .ToList(),
        };

        using var memory = new MemoryStream();
        BundleDocuments.Write(memory, bundle, BundleFormat.UniGetUI);
        return memory.ToArray();
    }

    public void MarkSaved() => HasUnsavedChanges = false;

    /// <summary>Script .ps1 com toda a coleção.</summary>
    public string CreateScript() => BundleInstallScript.Generate(_items
        .Select(item => (item.Row, BundleInstallScript.Command(item.Row, FromJson(item.Options), SkipsHashCheck(item.Row))))
        .ToList());

    /// <summary>Marca os pacotes da coleção que já estão instalados.</summary>
    public async Task RefreshInstalledAsync(CancellationToken cancellationToken)
    {
        if (_items.Count == 0)
            return;

        var installed = await orchestrator.GetInstalledAsync(null, cancellationToken);
        var keys = installed.Items
            .Select(package => (package.Identity.ProviderId.ToLowerInvariant(), package.Identity.PackageId.ToLowerInvariant()))
            .ToHashSet();
        foreach (var item in _items.Where(item => !item.Incompatible))
        {
            if (item.Row.State is PackageRowState.Idle or PackageRowState.AlreadyInstalled)
            {
                item.Row.State = keys.Contains((item.Row.Identity.ProviderId.ToLowerInvariant(), item.Row.Id.ToLowerInvariant()))
                    ? PackageRowState.AlreadyInstalled
                    : PackageRowState.Idle;
            }
        }
    }

    /// <summary>
    /// Instala as linhas na ordem. Como no UniGetUI, pula as incompatíveis e as já instaladas; os parâmetros
    /// não nulos substituem a opção do item.
    /// </summary>
    public async Task<IReadOnlyList<PackageOperationOutcome>> InstallAsync(
        IReadOnlyList<PackageRow> rows,
        CancellationToken cancellationToken,
        bool? elevated = null,
        bool? interactive = null,
        bool? skipHash = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var pending = rows.Select(Find)
            .OfType<Item>()
            .Where(item => !item.Incompatible && item.Row.State == PackageRowState.Idle)
            .ToList();
        foreach (var item in pending)
            item.Row.State = PackageRowState.Queued;

        var outcomes = new List<PackageOperationOutcome>(pending.Count);
        try
        {
            foreach (var item in pending)
            {
                item.Row.State = PackageRowState.Processing;
                var options = FromJson(item.Options);
                options = options with
                {
                    RunElevated = elevated ?? options.RunElevated,
                    Silent = interactive is { } ask ? !ask : options.Silent,
                };
                if (skipHash ?? BundleImportFilter.Flag(item.Options, "SkipHashCheck"))
                {
                    if (item.Row.Identity.ProviderId == "winget")
                        options = options with { CustomArguments = $"{options.CustomArguments} {IgnoreHashArgument}".Trim() };
                }

                var result = await orchestrator.InstallAsync(options.ToInstallRequest(item.Row), null, cancellationToken,
                    new OperationDescription(item.Row.Name, VersionAfter: options.Version ?? item.Row.Version));
                item.Row.State = result.IsSuccess ? PackageRowState.AlreadyInstalled : PackageRowState.Idle;
                outcomes.Add(new PackageOperationOutcome(item.Row, result));
            }
        }
        finally
        {
            foreach (var item in pending.Where(item => item.Row.State is PackageRowState.Queued or PackageRowState.Processing))
                item.Row.State = PackageRowState.Idle;
        }

        return outcomes;
    }

    private bool Append(Item item)
    {
        if (_items.Any(existing => existing.Row.RowKey == item.Row.RowKey))
            return false;

        _items.Add(item);
        return true;
    }

    private Item? Find(PackageRow row) => _items.FirstOrDefault(item => item.Row.RowKey == row.RowKey);

    private static JsonObject ParseOptions(string? json) =>
        json is null ? [] : JsonNode.Parse(json) as JsonObject ?? [];

    // Nomes dos campos iguais aos do InstallOptions do UniGetUI.
    private static PackageInstallOptions FromJson(JsonObject options)
    {
        var version = BundleImportFilter.Text(options, "Version");
        var arguments = string.Join(' ', BundleImportFilter.Strings(options, "CustomParameters_Install"));
        return new PackageInstallOptions(
            version.Length == 0 ? null : version,
            BundleImportFilter.Text(options, "InstallationScope") switch
            {
                "user" => PackageScope.User,
                "machine" => PackageScope.Machine,
                _ => PackageScope.Default,
            },
            Silent: !BundleImportFilter.Flag(options, "InteractiveInstallation"),
            Force: BundleImportFilter.Flag(options, "Force"),
            CustomArguments: arguments.Length == 0 ? null : arguments)
        {
            RunElevated = BundleImportFilter.Flag(options, "RunAsAdministrator"),
        };
    }

    private static JsonObject ToJson(PackageInstallOptions options, JsonObject target)
    {
        Set("Version", string.IsNullOrWhiteSpace(options.Version) ? null : JsonValue.Create(options.Version.Trim()));
        Set("InstallationScope", options.Scope switch
        {
            PackageScope.User => JsonValue.Create("user"),
            PackageScope.Machine => JsonValue.Create("machine"),
            _ => null,
        });
        Set("InteractiveInstallation", options.Silent ? null : JsonValue.Create(true));
        Set("Force", options.Force ? JsonValue.Create(true) : null);
        Set("CustomParameters_Install", string.IsNullOrWhiteSpace(options.CustomArguments)
            ? null
            : new JsonArray((JsonNode)JsonValue.Create(options.CustomArguments.Trim())));
        return target;

        void Set(string name, JsonNode? value)
        {
            if (value is null)
                target.Remove(name);
            else
                target[name] = value;
        }
    }
}
