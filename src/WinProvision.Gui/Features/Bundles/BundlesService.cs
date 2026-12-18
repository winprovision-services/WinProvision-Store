// Estado da coleção aberta. Porte adaptado de UniGetUI (PackageBundlesPage e PackageBundlesLoader)
// — Copyright (c) 2025 Martí Climent — MIT License. Ver THIRD-PARTY-NOTICES.md (BLOCO-43).
// A leitura e a escrita dos formatos ficam em BundleDocuments (Orchestration).
using WinProvision.Platform.Localization;
using WinProvision.Contracts.Settings;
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

public sealed class BundlesService(MultiProviderOrchestrator orchestrator, ISettingsStore? settings = null)
{
    /// <summary>Limite de leitura de um bundle, para não carregar arquivos grandes na RAM.</summary>
    public const long MaxBundleBytes = 16 * 1024 * 1024;


    // Item da coleção: a linha mostrada e o que vai para o arquivo.
    private sealed class Item(PackageRow row, JsonObject options, string? updates)
    {
        public PackageRow Row { get; } = row;
        public JsonObject Options { get; } = options;
        public string? Updates { get; } = updates;
        public bool Incompatible { get; init; }
        public string SourceText { get; init; } = "";
    }

    /// <summary>Quando devolve verdadeiro, a instalação em lote também reinstala os pacotes já instalados (BLOCO-131, experimental).</summary>
    public Func<bool>? IncludeInstalled { get; set; }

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
    public async Task<OperationResult<PendingBundle>> ReadAsync(ReadOnlyMemory<byte> utf8Json, CancellationToken cancellationToken = default)
    {
        // Configuração ilegível ou ausente equivale a "nada permitido".
        var loaded = settings is null ? null : (await settings.LoadAsync(cancellationToken)).Value?.InstallOptions;
        var policy = loaded is null
            ? BundleImportPolicy.Default
            : new BundleImportPolicy(
                Arguments: loaded.AllowCustomArguments && loaded.AllowImportingArguments,
                Commands: loaded.AllowPrePostCommands && loaded.AllowImportingCommands);
        return Read(utf8Json, policy);
    }

    public static OperationResult<PendingBundle> Read(ReadOnlyMemory<byte> utf8Json, BundleImportPolicy? policy = null)
    {
        if (utf8Json.Length > MaxBundleBytes)
            return OperationResults.Fail<PendingBundle>(OperationErrorCode.InvalidArgument, Localizer.T("The collection file exceeds 16 MB."));

        var parsed = BundleDocuments.Parse(utf8Json);
        if (!parsed.IsSuccess || parsed.Value is null)
            return OperationResults.Fail<PendingBundle>(parsed.ErrorCode, parsed.Message ?? Localizer.T("Could not read the collection."));

        var reports = new List<BundleReportPackage>();
        var entries = parsed.Value.Entries.Select(entry =>
        {
            var options = ParseOptions(entry.InstallationOptions);
            var findings = BundleImportFilter.Apply(options, policy);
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
                SourceText = local ? Localizer.T("Local PC") : "",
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

    public InstallOptions GetOptions(PackageRow row) => FromJson(Find(row)?.Options ?? []);

    public bool SkipsHashCheck(PackageRow row) => Find(row) is { } item && BundleImportFilter.Flag(item.Options, "SkipHashCheck");

    public void SetOptions(PackageRow row, InstallOptions options)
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
        var includeInstalled = IncludeInstalled?.Invoke() == true;
        var pending = rows.Select(Find)
            .OfType<Item>()
            .Where(item => !item.Incompatible
                && (item.Row.State == PackageRowState.Idle || (includeInstalled && item.Row.State == PackageRowState.AlreadyInstalled)))
            .ToList();
        // Quem já estava instalado volta a esse estado se a reinstalação falhar ou for cancelada.
        var restore = pending.ToDictionary(item => item, item => item.Row.State);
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
                options = options with { SkipHashCheck = skipHash ?? options.SkipHashCheck };

                var result = await orchestrator.InstallAsync(options.ToInstallRequest(item.Row), null, cancellationToken,
                    new OperationDescription(item.Row.Name, VersionAfter: options.Version ?? item.Row.Version));
                item.Row.State = result.IsSuccess ? PackageRowState.AlreadyInstalled : restore[item];
                outcomes.Add(new PackageOperationOutcome(item.Row, result));
            }
        }
        finally
        {
            foreach (var item in pending.Where(item => item.Row.State is PackageRowState.Queued or PackageRowState.Processing))
                item.Row.State = restore[item];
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
    private static InstallOptions FromJson(JsonObject options)
    {
        string? Text(string field) => BundleImportFilter.Text(options, field) is { Length: > 0 } text ? text : null;
        bool Flag(string field) => BundleImportFilter.Flag(options, field);
        bool FlagOr(string field) => options[field] is null || Flag(field);
        string? Joined(string field) =>
            BundleImportFilter.Strings(options, field) is { Count: > 0 } list ? string.Join(' ', list) : null;

        return new InstallOptions(
            Text("Version"),
            Text("InstallationScope") switch
            {
                "user" => PackageScope.User,
                "machine" => PackageScope.Machine,
                _ => PackageScope.Default,
            },
            Silent: !Flag("InteractiveInstallation"),
            Force: Flag("Force"),
            CustomArguments: Text("CustomArguments"))
        {
            RunElevated = Flag("RunAsAdministrator"),
            SkipHashCheck = Flag("SkipHashCheck"),
            PreRelease = Flag("PreRelease"),
            RemoveData = Flag("RemoveDataOnUninstall"),
            UninstallBeforeUpdate = Flag("UninstallBeforeUpdate"),
            Architecture = Text("Architecture"),
            InstallLocation = Text("CustomInstallLocation"),
            InstallParameters = Joined("CustomParameters_Install"),
            UpdateParameters = Joined("CustomParameters_Update"),
            UninstallParameters = Joined("CustomParameters_Uninstall"),
            PreInstallCommand = Text("PreInstallCommand"),
            PostInstallCommand = Text("PostInstallCommand"),
            PreUpdateCommand = Text("PreUpdateCommand"),
            PostUpdateCommand = Text("PostUpdateCommand"),
            PreUninstallCommand = Text("PreUninstallCommand"),
            PostUninstallCommand = Text("PostUninstallCommand"),
            AbortOnPreInstallFail = FlagOr("AbortOnPreInstallFail"),
            AbortOnPreUpdateFail = FlagOr("AbortOnPreUpdateFail"),
            AbortOnPreUninstallFail = FlagOr("AbortOnPreUninstallFail"),
            KillBeforeOperation = Joined("KillBeforeOperation")?.Replace(' ', ','),
        };
    }

    private static JsonObject ToJson(InstallOptions options, JsonObject target)
    {
        Text("Version", options.Version);
        Text("InstallationScope", options.Scope switch
        {
            PackageScope.User => "user",
            PackageScope.Machine => "machine",
            _ => null,
        });
        Flag("InteractiveInstallation", !options.Silent);
        Flag("Force", options.Force);
        Text("CustomArguments", options.CustomArguments);
        Flag("RunAsAdministrator", options.RunElevated);
        Flag("SkipHashCheck", options.SkipHashCheck);
        Flag("PreRelease", options.PreRelease);
        Flag("RemoveDataOnUninstall", options.RemoveData);
        Flag("UninstallBeforeUpdate", options.UninstallBeforeUpdate);
        Text("Architecture", options.Architecture);
        Text("CustomInstallLocation", options.InstallLocation);
        List("CustomParameters_Install", options.InstallParameters is { } i ? [i] : []);
        List("CustomParameters_Update", options.UpdateParameters is { } u ? [u] : []);
        List("CustomParameters_Uninstall", options.UninstallParameters is { } r ? [r] : []);
        Text("PreInstallCommand", options.PreInstallCommand);
        Text("PostInstallCommand", options.PostInstallCommand);
        Text("PreUpdateCommand", options.PreUpdateCommand);
        Text("PostUpdateCommand", options.PostUpdateCommand);
        Text("PreUninstallCommand", options.PreUninstallCommand);
        Text("PostUninstallCommand", options.PostUninstallCommand);
        Default("AbortOnPreInstallFail", options.AbortOnPreInstallFail);
        Default("AbortOnPreUpdateFail", options.AbortOnPreUpdateFail);
        Default("AbortOnPreUninstallFail", options.AbortOnPreUninstallFail);
        List("KillBeforeOperation", (options.KillBeforeOperation ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return target;

        void Text(string name, string? value) => Set(name, string.IsNullOrWhiteSpace(value) ? null : JsonValue.Create(value.Trim()));
        void Flag(string name, bool value) => Set(name, value ? JsonValue.Create(true) : null);
        void Default(string name, bool value) => Set(name, value ? null : JsonValue.Create(false));
        void List(string name, string[] values) =>
            Set(name, values.Length == 0 ? null : new JsonArray([.. values.Select(v => (JsonNode)JsonValue.Create(v))]));

        void Set(string name, JsonNode? value)
        {
            if (value is null)
                target.Remove(name);
            else
                target[name] = value;
        }
    }
}
