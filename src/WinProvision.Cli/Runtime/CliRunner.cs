using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using WinProvision.Contracts.Auth;
using WinProvision.Contracts.Gist;
using WinProvision.Cli.Output;
using WinProvision.Cli.Parsing;
using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Diagnostics;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Contracts.Scheduling;
using WinProvision.Contracts.Settings;
using WinProvision.Core.Diagnostics;
using WinProvision.Core.Tools;
using WinProvision.Engine.Base.Bundles;
using WinProvision.Orchestration;
using WinProvision.Platform.CloudBackup;
using WinProvision.Platform.LanDistribution;
using WinProvision.Platform.Scheduler;
using WinProvision.Platform.Settings;
using WinProvision.Providers.Provisioning.Office;
using WinProvision.Providers.Provisioning.Orchestrator;

namespace WinProvision.Cli.Runtime;

/// <summary>
/// Executa um comando já analisado. Não conhece especialistas: fala só com <see cref="MultiProviderOrchestrator"/>,
/// <see cref="ICliEngines"/> e <see cref="ProvisioningOrchestrator"/>.
/// </summary>
public sealed class CliRunner(CliServices services, TextWriter stdout, TextWriter stderr)
{
    private const int DefaultSearchLimit = 25;
    private const int ShowSearchLimit = 50;
    private const int DefaultLogLines = 100;

    public async Task<int> RunAsync(IReadOnlyList<string> args, CancellationToken cancellationToken = default)
    {
        CliArguments cli;
        try
        {
            cli = CliParser.Parse(args);
        }
        catch (CliUsageException ex)
        {
            stderr.WriteLine($"erro de sintaxe: {ex.Message}");
            stderr.WriteLine("Use 'winprovision --help' para ver a sintaxe.");
            return ExitCodes.Usage;
        }

        if (cli.ShowHelp)
        {
            stdout.Write(CliHelp.Text);
            return ExitCodes.Success;
        }

        try
        {
            return cli.Verb switch
            {
                "search" => await SearchAsync(cli, cancellationToken),
                "show" => await ShowAsync(cli, cancellationToken),
                "list" => await ListAsync(cli, cancellationToken),
                "updates" => await UpdatesAsync(cli, cancellationToken),
                "install" => await InstallAsync(cli, cancellationToken),
                "upgrade" => await UpgradeAsync(cli, cancellationToken),
                "uninstall" => await UninstallAsync(cli, cancellationToken),
                "source" => await SourceVerbAsync(cli, cancellationToken),
                "export" => await ExportAsync(cli, cancellationToken),
                "import" => await ImportAsync(cli, cancellationToken),
                "doctor" => await DoctorAsync(cli, cancellationToken),
                "bootstrap" => await BootstrapAsync(cli, cancellationToken),
                "error" => ErrorVerb(cli),
                "apply" => await ApplyAsync(cli, cancellationToken),
                "config" => await ConfigAsync(cli, cancellationToken),
                "logs" => await LogsAsync(cli, cancellationToken),
                "schedule" => await ScheduleAsync(cli, cancellationToken),
                "self-update" => await SelfUpdateAsync(cli, cancellationToken),
                "backup" => await BackupAsync(cli, cancellationToken),
                "lan" => await LanAsync(cli, cancellationToken),
                "office" => await OfficeAsync(cli, cancellationToken),
                _ => ExitCodes.Usage,
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            stderr.WriteLine("Operação cancelada.");
            return ExitCodes.Cancelled;
        }
    }

    /// <summary><c>winprovision office install|download|export-xml</c> (BLOCO-85).</summary>
    private async Task<int> OfficeAsync(CliArguments cli, CancellationToken ct)
    {
        var command = $"office {cli.Subcommand}";
        var product = cli.Value("product")!;
        var plan = new OfficeDeploymentPlan(
            product,
            cli.Value("lang") is { } languages ? CliParser.SplitList(languages) : ["pt-br"],
            cli.Value("exclude") is { } excluded ? CliParser.SplitList(excluded) : [],
            cli.Value("channel") ?? OfficeCatalog.DefaultChannel(product),
            cli.Value("arch") ?? "64",
            RemoveMsi: cli.Has("remove-msi"),
            UpdatesEnabled: !cli.Has("no-updates"));

        // Valida o plano antes de qualquer download; é também o conteúdo do export-xml.
        var xml = OfficeConfigurationBuilder.Build(plan);
        if (!xml.IsSuccess || xml.Value is null)
            return EmitOperation(cli, command, product, OperationResult.Fail(xml.ErrorCode, xml.Message ?? "Configuração do Office inválida."));

        if (cli.Subcommand == "export-xml")
        {
            var path = Path.GetFullPath(cli.Value("out")!);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllTextAsync(path, xml.Value, ct);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return EmitOperation(cli, command, product,
                    OperationResult.Fail(OperationErrorCode.Unknown, $"Não foi possível gravar '{path}': {ex.Message}"));
            }

            return EmitOperation(cli, command, product, OperationResult.Ok($"Configuração gravada em '{path}'."));
        }

        // O setup.exe roda elevado, então a origem do ODT e o SHA-256 são sempre explícitos.
        var url = cli.Value("odt-url") ?? Environment.GetEnvironmentVariable("WINPROVISION_ODT_URL");
        var sha256 = cli.Value("odt-sha256") ?? Environment.GetEnvironmentVariable("WINPROVISION_ODT_SHA256");
        if (!Uri.TryCreate(url, UriKind.Absolute, out var toolUrl) || string.IsNullOrWhiteSpace(sha256))
            return EmitOperation(cli, command, product, OperationResult.Fail(OperationErrorCode.InvalidArgument,
                "Informe o Office Deployment Tool: --odt-url <https> e --odt-sha256 <hash>, ou WINPROVISION_ODT_URL e WINPROVISION_ODT_SHA256."));

        if (services.Provisioning is not { } provisioning)
            return EmitOperation(cli, command, product,
                OperationResult.Fail(OperationErrorCode.NotSupported, "O motor do Office não está disponível."));

        var tool = new OfficeDeploymentToolSource(toolUrl, sha256.Trim());
        var result = cli.Subcommand == "download"
            ? await provisioning.DownloadOfficeAsync(tool, plan, Path.GetFullPath(cli.Value("out")!), ProgressFor(cli), ct)
            : await provisioning.InstallOfficeAsync(tool, plan, ProgressFor(cli), ct);
        return EmitOperation(cli, command, product, result);
    }

    /// <summary>Converte o nome de fonte da CLI no identificador do provedor. <c>null</c> ou <c>all</c> significa todos.</summary>
    public static string? ProviderIdFor(string? source) => source switch
    {
        null or "all" => null,
        "winget" => ProviderIds.WinGet,
        "msstore" => ProviderIds.MicrosoftStore,
        "choco" or "chocolatey" => ProviderIds.Chocolatey,
        "winps" => ProviderIds.WindowsPowerShell,
        "pwsh" => ProviderIds.PowerShell7,
        _ => null,
    };

    public static PackageScope ParseScope(string? scope) => scope switch
    {
        "user" => PackageScope.User,
        "machine" => PackageScope.Machine,
        _ => PackageScope.Default,
    };

    private async Task<int> SearchAsync(CliArguments cli, CancellationToken ct)
    {
        var query = cli.Positional(0)!;
        var limit = LimitOf(cli);
        var result = await QueryAsync<PackageSearchResult>(
            cli.Value("source"),
            orchestrator => orchestrator.SearchAsync(query, limit, null, ct),
            (provider, token) => provider.SearchAsync(query, limit, token),
            ct);

        var exact = cli.Has("exact");
        var matches = result.Items
            .Where(package => !exact || Same(package.Name, query) || Same(package.Identity.PackageId, query))
            .ToList();

        var items = matches.Select(package => PackageItem(package.Identity, package.Name, package.Version, null)).ToList();
        var code = matches.Count == 0 ? ExitCodes.Failure : ExitCodes.Success;
        var message = matches.Count == 0 ? "Nenhum pacote encontrado." : null;
        return Emit(cli, "search", code, StatusFor(code), message, items, FailuresOf(result));
    }

    private async Task<int> ShowAsync(CliArguments cli, CancellationToken ct)
    {
        var id = cli.Positional(0)!;
        if (cli.Has("versions"))
            return await ShowVersionsAsync(cli, id, ct);

        var result = await QueryAsync<PackageSearchResult>(
            cli.Value("source"),
            orchestrator => orchestrator.SearchAsync(id, ShowSearchLimit, null, ct),
            (provider, token) => provider.SearchAsync(id, ShowSearchLimit, token),
            ct);

        var matches = result.Items.Where(package => Same(package.Identity.PackageId, id)).ToList();
        var items = matches.Select(package => PackageItem(package.Identity, package.Name, package.Version, null)).ToList();
        var code = matches.Count == 0 ? ExitCodes.Failure : ExitCodes.Success;
        var message = matches.Count == 0 ? $"Pacote '{id}' não encontrado." : null;
        return Emit(cli, "show", code, StatusFor(code), message, items, FailuresOf(result));
    }

    /// <summary>Lists every version the provider offers for one package (<c>show --versions</c>), in the order the provider reports them.</summary>
    private async Task<int> ShowVersionsAsync(CliArguments cli, string id, CancellationToken ct)
    {
        var providerId = ProviderIdFor(cli.Value("source")) ?? ProviderIds.WinGet;
        var resolved = services.Registry.Resolve(providerId);
        if (!resolved.IsSuccess || resolved.Value is null)
            return Emit(cli, "show", ExitCodes.Failure, StatusFor(ExitCodes.Failure), null, null,
                [new CliFailure(providerId, nameof(OperationErrorCode.ProviderUnavailable), resolved.Message ?? "provedor indisponível.")]);

        if (resolved.Value is not IPackageDetailsProvider details)
            return Emit(cli, "show", ExitCodes.Failure, StatusFor(ExitCodes.Failure), null, null,
                [new CliFailure(providerId, nameof(OperationErrorCode.NotSupported), $"'show --versions' não é suportado pelo provedor {providerId}.")]);

        var versions = await details.ListVersionsAsync(new PackageIdentity(providerId, id), ct);
        if (versions.Value is null)
            return Emit(cli, "show", ExitCodes.Failure, StatusFor(ExitCodes.Failure), null, null,
                [new CliFailure(providerId, nameof(OperationErrorCode.Unknown), versions.Message ?? $"falha ao listar versões de '{id}'.")]);

        var items = versions.Value.Select(version => PackageItem(new PackageIdentity(providerId, id), id, version, null)).ToList();
        var message = items.Count == 0 ? $"Nenhuma versão encontrada para '{id}'." : null;
        var code = items.Count == 0 ? ExitCodes.Failure : ExitCodes.Success;
        return Emit(cli, "show", code, StatusFor(code), message, items);
    }

    private async Task<int> ListAsync(CliArguments cli, CancellationToken ct)
    {
        var filter = cli.Value("query");
        var result = await QueryAsync<InstalledPackage>(
            cli.Value("source"),
            orchestrator => orchestrator.GetInstalledAsync(null, ct),
            (provider, token) => provider.GetInstalledAsync(token),
            ct);

        var items = result.Items
            .Where(package => filter is null || Contains(package.Name, filter) || Contains(package.Identity.PackageId, filter))
            .Select(package => PackageItem(package.Identity, package.Name, package.InstalledVersion, package.AvailableVersion))
            .ToList();

        var message = items.Count == 0 ? "Nenhum pacote instalado encontrado." : null;
        return Emit(cli, "list", ExitCodes.Success, StatusFor(ExitCodes.Success), message, items, FailuresOf(result));
    }

    private async Task<int> UpdatesAsync(CliArguments cli, CancellationToken ct)
    {
        var result = await QueryAsync<InstalledPackage>(
            cli.Value("source"),
            orchestrator => orchestrator.GetUpgradesAsync(includeUnknown: cli.Has("include-unknown"), cancellationToken: ct),
            (provider, token) => provider.GetUpgradesAsync(cli.Has("include-unknown"), token),
            ct);

        var items = result.Items
            .Select(package => PackageItem(package.Identity, package.Name, package.InstalledVersion, package.AvailableVersion))
            .ToList();

        var message = items.Count == 0 ? "Nenhuma atualização disponível." : null;
        return Emit(cli, "updates", ExitCodes.Success, StatusFor(ExitCodes.Success), message, items, FailuresOf(result));
    }

    private async Task<int> InstallAsync(CliArguments cli, CancellationToken ct)
    {
        var id = cli.Positional(0)!;
        var providerId = ProviderIdFor(cli.Value("source")) ?? ProviderIds.WinGet;
        var request = new InstallRequest(
            new PackageIdentity(providerId, id),
            cli.Value("version"),
            ParseScope(cli.Value("scope")),
            Silent: !cli.Has("interactive"),
            CustomArguments: cli.Value("override"),
            Force: cli.Has("force"));

        var result = await services.Packages.InstallAsync(request, ProgressFor(cli), ct);
        return EmitOperation(cli, "install", $"{id} ({providerId})", result);
    }

    private async Task<int> UpgradeAsync(CliArguments cli, CancellationToken ct)
    {
        var progress = ProgressFor(cli);

        if (!cli.Has("all"))
        {
            var id = cli.Positional(0)!;
            var providerId = ProviderIdFor(cli.Value("source")) ?? ProviderIds.WinGet;
            var single = await services.Packages.UpgradeAsync(
                new InstallRequest(new PackageIdentity(providerId, id)), progress, ct);
            return EmitOperation(cli, "upgrade", $"{id} ({providerId})", single);
        }

        var includeUnknown = cli.Has("include-unknown");
        var upgrades = await QueryAsync<InstalledPackage>(
            cli.Value("source"),
            orchestrator => orchestrator.GetUpgradesAsync(includeUnknown: includeUnknown, cancellationToken: ct),
            (provider, token) => provider.GetUpgradesAsync(includeUnknown, token),
            ct);

        var failures = FailuresOf(upgrades);
        var items = new List<CliItem>();
        var code = upgrades.Items.Count == 0 && failures.Count > 0 ? ExitCodes.Failure : ExitCodes.Success;

        foreach (var package in upgrades.Items)
        {
            ct.ThrowIfCancellationRequested();
            var result = await services.Packages.UpgradeAsync(new InstallRequest(package.Identity), progress, ct);
            code = ExitCodes.Combine(code, ExitCodes.From(result));
            items.Add(OperationItem(package.Identity.PackageId, package.Identity.ProviderId, package.Name, result));
            if (!result.IsSuccess)
                failures.Add(FailureOf($"{package.Identity.ProviderId}/{package.Identity.PackageId}", result));
        }

        var message = upgrades.Items.Count == 0 ? "Nenhuma atualização disponível." : null;
        return Emit(cli, "upgrade", code, StatusFor(code), message, items, failures);
    }

    private async Task<int> UninstallAsync(CliArguments cli, CancellationToken ct)
    {
        var id = cli.Positional(0)!;
        var providerId = ProviderIdFor(cli.Value("source")) ?? ProviderIds.WinGet;
        var request = new UninstallRequest(new PackageIdentity(providerId, id), ParseScope(cli.Value("scope")), Silent: true);
        var result = await services.Packages.UninstallAsync(request, ProgressFor(cli), ct);
        return EmitOperation(cli, "uninstall", $"{id} ({providerId})", result);
    }

    /// <summary>
    /// Gerenciamento de fontes. <c>list</c> lista os provedores registrados. <c>add</c>, <c>remove</c> e <c>reset</c>
    /// são delegados ao provedor que implementa <see cref="IPackageSourceProvider"/>; se não implementa, falham com
    /// <c>NotSupported</c> sem alterar nada.
    /// </summary>
    private async Task<int> SourceVerbAsync(CliArguments cli, CancellationToken ct)
    {
        if (cli.Subcommand == "list")
        {
            var filter = ProviderIdFor(cli.Value("provider"));
            var items = new List<CliItem>();
            foreach (var providerId in services.Registry.ProviderIds.Where(id => filter is null || id == filter))
            {
                var resolved = services.Registry.Resolve(providerId);
                items.Add(new CliItem("source", null, providerId, null, null, null,
                    resolved.IsSuccess ? "disponível" : "indisponível",
                    resolved.IsSuccess ? null : resolved.Message));
            }

            return Emit(cli, "source list", ExitCodes.Success, "success", null, items);
        }

        var targetId = ProviderIdFor(cli.Value("provider")) ?? ProviderIds.WinGet;
        var targetResolved = services.Registry.Resolve(targetId);
        if (!targetResolved.IsSuccess || targetResolved.Value is null)
        {
            var unavailable = new CliFailure(targetId, nameof(OperationErrorCode.ProviderUnavailable), targetResolved.Message ?? "provedor indisponível.");
            return Emit(cli, $"source {cli.Subcommand}", ExitCodes.Failure, "failed", null, null, [unavailable]);
        }

        if (targetResolved.Value is not IPackageSourceProvider targetSources)
        {
            var unsupported = new CliFailure(targetId, nameof(OperationErrorCode.NotSupported),
                $"'source {cli.Subcommand}' não é suportado pelo provedor {targetId}. Nenhuma alteração foi feita.");
            return Emit(cli, $"source {cli.Subcommand}", ExitCodes.Failure, "failed", null, null, [unsupported]);
        }

        var result = cli.Subcommand switch
        {
            "add" => await targetSources.AddSourceAsync(cli.Value("name")!, cli.Value("url")!, ct),
            "remove" => await targetSources.RemoveSourceAsync(cli.Value("name")!, ct),
            _ => await targetSources.ResetSourcesAsync(ct),
        };
        return EmitOperation(cli, $"source {cli.Subcommand}", targetId, result);
    }

    private async Task<int> ExportAsync(CliArguments cli, CancellationToken ct)
    {
        var fullPath = Path.GetFullPath(cli.Positional(0)!);
        var snapshot = await services.Packages.SnapshotBundleAsync(null, ct);
        var filter = ProviderIdFor(cli.Value("source"));
        var includeVersions = cli.Has("include-versions");

        var entries = snapshot.Items
            .Where(entry => filter is null || entry.ProviderId == filter)
            .Select(entry => includeVersions ? entry : entry with { Version = null })
            .ToList();

        var format = fullPath.EndsWith(".ubundle", StringComparison.OrdinalIgnoreCase)
            ? BundleFormat.UniGetUI
            : BundleFormat.Winget;

        try
        {
            using var stream = File.Create(fullPath);
            PackageBundleCodec.Write(stream, new PackageBundle(entries), format);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var failure = new CliFailure(fullPath, "Unknown", $"não foi possível gravar o bundle: {ex.Message}");
            return Emit(cli, "export", ExitCodes.Failure, "failed", null, null, [failure]);
        }

        var code = ExitCodes.Success;
        return Emit(cli, "export", code, StatusFor(code),
            $"{entries.Count} pacote(s) exportado(s) para {fullPath}.", null, FailuresOf(snapshot));
    }

    private async Task<int> ImportAsync(CliArguments cli, CancellationToken ct)
    {
        var fullPath = Path.GetFullPath(cli.Positional(0)!);
        if (!File.Exists(fullPath))
        {
            return Emit(cli, "import", ExitCodes.Usage, "invalid_argument", null, null,
                [new CliFailure(fullPath, nameof(OperationErrorCode.InvalidArgument), "arquivo de bundle não encontrado.")]);
        }

        var parsed = PackageBundleCodec.Parse(await File.ReadAllBytesAsync(fullPath, ct));
        if (!parsed.IsSuccess || parsed.Value is null)
        {
            return Emit(cli, "import", ExitCodes.From(parsed), "invalid_argument", null, null,
                [FailureOf(fullPath, parsed)]);
        }

        var ignoreVersions = cli.Has("ignore-versions");
        var entries = parsed.Value.Entries
            .Select(entry => ignoreVersions ? entry with { Version = null } : entry)
            .ToList();

        var applied = await services.Packages.ApplyBundleAsync(new PackageBundle(entries), ProgressFor(cli), ct);

        var ignoreUnavailable = cli.Has("ignore-unavailable");
        var items = new List<CliItem>();
        var failures = new List<CliFailure>();
        var code = ExitCodes.Success;
        var skipped = 0;

        foreach (var item in applied)
        {
            var result = item.Result;
            var unavailable = result.ErrorCode is OperationErrorCode.PackageNotFound or OperationErrorCode.ProviderUnavailable;
            if (!result.IsSuccess && ignoreUnavailable && unavailable)
            {
                skipped++;
                items.Add(OperationItem(item.Entry.PackageId, item.Entry.ProviderId, item.Entry.Name, result, "ignorado"));
                continue;
            }

            code = ExitCodes.Combine(code, ExitCodes.From(result));
            items.Add(OperationItem(item.Entry.PackageId, item.Entry.ProviderId, item.Entry.Name, result));
            if (!result.IsSuccess)
                failures.Add(FailureOf($"{item.Entry.ProviderId}/{item.Entry.PackageId}", result));
        }

        var message = $"{applied.Count} pacote(s) processado(s), {skipped} ignorado(s).";
        return Emit(cli, "import", code, StatusFor(code), message, items, failures);
    }

    private async Task<int> DoctorAsync(CliArguments cli, CancellationToken ct)
    {
        var items = new List<CliItem>();
        var environment = services.Environment.GetCurrent();
        var healthy = true;

        items.Add(new CliItem("check", null, "privilégios", null, null, null,
            environment.Privilege == PrivilegeLevel.StandardUser ? "info" : "ok", environment.Privilege.ToString()));
        items.Add(new CliItem("check", null, "arquitetura", null, null, null, "info", environment.Architecture));

        var toolsPresent = Directory.Exists(services.ToolsRoot);
        items.Add(new CliItem("check", null, "tools", null, null, null, toolsPresent ? "ok" : "missing", services.ToolsRoot));
        healthy &= await CheckToolsAsync(items, ct);

        foreach (var providerId in services.Registry.ProviderIds)
        {
            var resolved = services.Registry.Resolve(providerId);
            if (!resolved.IsSuccess || resolved.Value is null)
            {
                items.Add(new CliItem("engine", null, providerId, null, null, null, "unavailable", resolved.Message));
                healthy = false;
                continue;
            }

            var health = await resolved.Value.CheckHealthAsync(ct);
            var ready = health.IsSuccess && health.Value is true;
            items.Add(new CliItem("engine", null, providerId, null, null, null,
                ready ? "ok" : "fail", health.Message ?? (ready ? "pronto" : "indisponível")));
            healthy &= ready;
        }

        var code = healthy ? ExitCodes.Success : ExitCodes.Failure;
        return Emit(cli, "doctor", code, StatusFor(code), null, items);
    }

    /// <summary>
    /// Verifies every required tool through <see cref="IToolLocator"/>: binary present, SHA-256 declared and matching.
    /// Adds one item per tool and returns false when any of them is not usable.
    /// </summary>
    private async Task<bool> CheckToolsAsync(List<CliItem> items, CancellationToken ct)
    {
        var allUsable = true;
        foreach (var name in ToolCatalog.Required)
        {
            var resolved = await services.Tools.ResolveAsync(name, ct);
            if (resolved.Value is { } tool)
            {
                items.Add(new CliItem("tool", null, name, name, tool.Version, null, "ok",
                    $"sha256 {tool.Sha256[..16]}… verificado"));
                continue;
            }

            allUsable = false;
            var status = resolved.ErrorCode == OperationErrorCode.ProviderUnavailable ? "missing" : "fail";
            items.Add(new CliItem("tool", null, name, name, null, null, status, resolved.Message));
        }

        return allUsable;
    }

    private async Task<int> BootstrapAsync(CliArguments cli, CancellationToken ct)
    {
        var target = cli.Positional(0) ?? "all";
        var force = cli.Has("force");
        var engines = target switch
        {
            "all" => new[] { ProviderIds.WinGet, ProviderIds.MicrosoftStore, ProviderIds.Chocolatey, ProviderIds.WindowsPowerShell, ProviderIds.PowerShell7 },
            "winget" => new[] { ProviderIds.WinGet },
            "msstore" => new[] { ProviderIds.MicrosoftStore },
            "choco" => new[] { ProviderIds.Chocolatey },
            "winps" => new[] { ProviderIds.WindowsPowerShell },
            "pwsh" => new[] { ProviderIds.PowerShell7 },
            _ => Array.Empty<string>(),
        };

        var items = new List<CliItem>();
        var failures = new List<CliFailure>();
        var code = ExitCodes.Success;

        foreach (var engineId in engines)
        {
            var health = await services.Engines.CheckHealthAsync(engineId, ct);
            if (health.IsSuccess && health.Value is true && !force)
            {
                items.Add(new CliItem("engine", null, engineId, null, null, null, "ok", "já disponível"));
                continue;
            }

            var result = await services.Engines.ProvisionAsync(engineId, ProgressFor(cli), ct);
            code = ExitCodes.Combine(code, ExitCodes.From(result));
            items.Add(new CliItem("engine", null, engineId, null, null, null, StatusName(result.Status), result.Message));
            if (!result.IsSuccess)
                failures.Add(FailureOf(engineId, result));
        }

        if (target is "all" or "tools" && !await CheckToolsAsync(items, ct))
            code = ExitCodes.Combine(code, ExitCodes.Failure);

        return Emit(cli, "bootstrap", code, StatusFor(code), null, items, failures);
    }

    private int ErrorVerb(CliArguments cli)
    {
        var raw = cli.Positional(0)!;
        if (!ErrorCodeCatalog.TryParse(raw, out var code))
        {
            return Emit(cli, "error", ExitCodes.Usage, "invalid_argument", null, null,
                [new CliFailure(raw, nameof(OperationErrorCode.InvalidArgument), "código inválido; use decimal ou 0x hexadecimal.")]);
        }

        var entry = ErrorCodeCatalog.Find(code);
        if (entry is null)
        {
            return Emit(cli, "error", ExitCodes.Failure, "failed", null, null,
                [new CliFailure($"0x{code:X8}", nameof(OperationErrorCode.Unknown), "código não reconhecido.")]);
        }

        return Emit(cli, "error", ExitCodes.Success, "success",
            $"0x{code:X8}  {entry.Name}  {entry.Description}");
    }

    private async Task<int> ApplyAsync(CliArguments cli, CancellationToken ct)
    {
        var fullPath = Path.GetFullPath(cli.Positional(0)!);
        if (!File.Exists(fullPath))
        {
            return Emit(cli, "apply", ExitCodes.Usage, "invalid_argument", null, null,
                [new CliFailure(fullPath, nameof(OperationErrorCode.InvalidArgument), "perfil não encontrado.")]);
        }

        var parsed = ProvisioningProfileCodec.Parse(await File.ReadAllTextAsync(fullPath, ct));
        if (!parsed.IsSuccess || parsed.Value is null)
        {
            return Emit(cli, "apply", ExitCodes.From(parsed), "invalid_argument", null, null,
                [FailureOf(fullPath, parsed)]);
        }

        if (services.Provisioning is null)
        {
            return Emit(cli, "apply", ExitCodes.Failure, "failed", null, null,
                [new CliFailure(fullPath, nameof(OperationErrorCode.ProviderUnavailable), "motor de provisionamento indisponível.")]);
        }

        var phase = ParsePhase(cli.Value("phase")!);
        var resumeCommand = phase == ExecutionPhase.SetupComplete
            ? ProvisioningPaths.Default.BuildResumeCommand(services.ExecutablePath)
            : null;

        using var log = await OpenPhaseLog(phase);
        log?.Log(LogLevel.Info, "apply", $"Início da fase {phase} com o perfil {fullPath}.");

        var result = await services.Provisioning.ApplyAsync(
            parsed.Value, phase, resumeCommand, cli.Has("continue-on-error"), ProgressFor(cli), ct);
        log?.Log(result.IsSuccess ? LogLevel.Info : LogLevel.Error, "apply",
            $"Fim da fase {phase}: {StatusName(result.Status)} {result.Message}".TrimEnd());

        return EmitOperation(cli, "apply", $"{phase} ({fullPath})", result);
    }

    /// <summary>
    /// Preferências gerais. Chaves, faixas e valores são validados por <see cref="SettingCatalog"/> antes de qualquer
    /// gravação; uma falha de validação não altera o arquivo.
    /// </summary>
    private async Task<int> ConfigAsync(CliArguments cli, CancellationToken ct)
    {
        var command = $"config {cli.Subcommand}";
        var store = services.Settings;
        if (store is null)
        {
            return Emit(cli, command, ExitCodes.Failure, StatusFor(ExitCodes.Failure), null, null,
                [new CliFailure("config", nameof(OperationErrorCode.ProviderUnavailable), "armazenamento de configurações indisponível.")]);
        }

        switch (cli.Subcommand)
        {
            case "list":
            {
                var loaded = await store.LoadAsync(ct);
                if (!loaded.IsSuccess || loaded.Value is null)
                    return EmitOperation(cli, command, "configurações", loaded);

                var items = SettingCatalog.All.Select(definition => SettingItem(definition, loaded.Value)).ToList();
                return Emit(cli, command, ExitCodes.Success, StatusName(OperationStatus.Success), null, items);
            }
            case "get":
            {
                var key = cli.Positional(0)!;
                if (!SettingCatalog.TryFind(key, out var definition))
                    return UnknownSetting(cli, command, key);

                var loaded = await store.LoadAsync(ct);
                if (!loaded.IsSuccess || loaded.Value is null)
                    return EmitOperation(cli, command, key, loaded);

                return Emit(cli, command, ExitCodes.Success, StatusName(OperationStatus.Success), null,
                    [SettingItem(definition, loaded.Value)]);
            }
            case "set":
            {
                var key = cli.Positional(0)!;
                if (!SettingCatalog.TryFind(key, out var definition))
                    return UnknownSetting(cli, command, key);

                var loaded = await store.LoadAsync(ct);
                if (!loaded.IsSuccess || loaded.Value is null)
                    return EmitOperation(cli, command, key, loaded);

                var updated = SettingCatalog.Apply(loaded.Value, definition, cli.Positional(1)!);
                if (!updated.IsSuccess || updated.Value is null)
                    return EmitOperation(cli, command, key, updated);

                return EmitOperation(cli, command, key, await store.SaveAsync(updated.Value, ct));
            }
            case "reset":
                return EmitOperation(cli, command, "valores padrão", await store.SaveAsync(new AppSettings(), ct));
            case "export":
            {
                var path = Path.GetFullPath(cli.Positional(0)!);
                return EmitOperation(cli, command, path, await store.ExportAsync(path, ct));
            }
            default:
            {
                var path = Path.GetFullPath(cli.Positional(0)!);
                return EmitOperation(cli, command, path, await store.ImportAsync(path, ct));
            }
        }
    }

    private async Task<int> LogsAsync(CliArguments cli, CancellationToken ct)
    {
        var command = $"logs {cli.Subcommand}";
        var reader = services.Logs;
        if (reader is null)
        {
            return Emit(cli, command, ExitCodes.Failure, StatusFor(ExitCodes.Failure), null, null,
                [new CliFailure("logs", nameof(OperationErrorCode.ProviderUnavailable), "armazenamento de logs indisponível.")]);
        }

        switch (cli.Subcommand)
        {
            case "list":
            {
                var listed = await reader.ListAsync(ct);
                if (!listed.IsSuccess || listed.Value is null)
                    return EmitOperation(cli, command, "logs", listed);

                var items = listed.Value.Select(info => new CliItem("log", null, info.Source, null, null, null,
                    info.Exists ? "present" : "absent",
                    info.Exists ? $"{info.Bytes} bytes, {info.RotatedFiles} rotação(ões)" : "sem registros")).ToList();
                return Emit(cli, command, ExitCodes.Success, StatusName(OperationStatus.Success), null, items);
            }
            case "tail":
            {
                var source = cli.Value("source");
                var query = new LogQuery(source, SeverityOf(cli.Value("level")), LinesOf(cli));
                var tailed = await reader.TailAsync(query, ct);
                if (!tailed.IsSuccess || tailed.Value is null)
                    return EmitOperation(cli, command, source ?? "logs", tailed);

                var items = tailed.Value.Select(entry => new CliItem("log", null, entry.Source, entry.Module,
                    entry.Timestamp?.ToString("O", CultureInfo.InvariantCulture), null,
                    entry.Severity?.ToString(), entry.Message)).ToList();
                var message = items.Count == 0 ? "Nenhum registro encontrado." : null;
                return Emit(cli, command, ExitCodes.Success, StatusName(OperationStatus.Success), message, items);
            }
            case "clear":
            {
                var source = cli.Value("source");
                return EmitOperation(cli, command, source ?? "todos os logs", await reader.ClearAsync(source, ct));
            }
            default:
            {
                if (services.Diagnostics is null)
                {
                    return Emit(cli, command, ExitCodes.Failure, StatusFor(ExitCodes.Failure), null, null,
                        [new CliFailure("logs", nameof(OperationErrorCode.ProviderUnavailable), "gerador de diagnóstico indisponível.")]);
                }

                var path = Path.GetFullPath(cli.Positional(0)!);
                var exported = await services.Diagnostics.ExportAsync(path, DoctorReportAsync, ct);
                if (!exported.IsSuccess || exported.Value is null)
                    return EmitOperation(cli, command, path, exported);

                var summary = exported.Value;
                var message = $"Pacote de diagnóstico gerado: {summary.Path} ({summary.LogFiles} log(s), {summary.ToolFiles} arquivo(s) em Tools/).";
                return Emit(cli, command, ExitCodes.Success, StatusName(OperationStatus.Success), message);
            }
        }
    }

    /// <summary>
    /// Agendamento de manutenção (BLOCO-23). Sem processo residente: as tarefas ficam no Agendador de Tarefas do Windows.
    /// </summary>
    private async Task<int> ScheduleAsync(CliArguments cli, CancellationToken ct)
    {
        var command = $"schedule {cli.Subcommand}";
        var scheduler = services.Scheduler;
        if (scheduler is null)
        {
            return Emit(cli, command, ExitCodes.Failure, StatusFor(ExitCodes.Failure), null, null,
                [new CliFailure("schedule", nameof(OperationErrorCode.ProviderUnavailable), "agendador indisponível.")]);
        }

        switch (cli.Subcommand)
        {
            case "list":
            case "status":
            {
                var listed = await scheduler.ListAsync(inspectTaskScheduler: cli.Subcommand == "status", ct);
                if (!listed.IsSuccess || listed.Value is null)
                    return EmitOperation(cli, command, "agendamento", listed);

                var filter = cli.Positional(0);
                var items = listed.Value
                    .Where(task => filter is null || MaintenanceTaskNames.TryParse(filter, out var wanted) && wanted == task.Kind)
                    .Select(TaskItem)
                    .ToList();
                return Emit(cli, command, ExitCodes.Success, StatusName(OperationStatus.Success), null, items);
            }
            case "enable":
            {
                var kind = TaskOf(cli);
                var hours = cli.Value("interval") is { } raw
                    ? int.Parse(raw, CultureInfo.InvariantCulture)
                    : MaintenanceTaskNames.DefaultIntervalHours(kind);
                return EmitOperation(cli, command, MaintenanceTaskNames.Name(kind),
                    await scheduler.EnableAsync(kind, hours, services.ExecutablePath, ct));
            }
            case "disable":
            {
                var kind = TaskOf(cli);
                return EmitOperation(cli, command, MaintenanceTaskNames.Name(kind), await scheduler.DisableAsync(kind, ct));
            }
            default:
            {
                var kind = TaskOf(cli);
                return EmitOperation(cli, command, MaintenanceTaskNames.Name(kind),
                    await scheduler.RunAsync(kind, cli.Has("background"), ct));
            }
        }
    }

    /// <summary>
    /// Atualização do próprio WinProvision (BLOCO-24). Sem <c>--apply</c> apenas consulta o release (padrão: <c>--check</c>).
    /// </summary>
    private async Task<int> SelfUpdateAsync(CliArguments cli, CancellationToken ct)
    {
        const string command = "self-update";
        var updater = services.SelfUpdate;
        if (updater is null)
        {
            return Emit(cli, command, ExitCodes.Failure, StatusFor(ExitCodes.Failure), null, null,
                [new CliFailure("self-update", nameof(OperationErrorCode.ProviderUnavailable), "atualizador indisponível.")]);
        }

        if (cli.Has("apply"))
            return EmitOperation(cli, command, "WinProvision", await updater.ApplyAsync(ct));

        var check = await updater.CheckAsync(ct);
        if (!check.IsSuccess || check.Value is null)
            return EmitOperation(cli, command, "WinProvision", check);

        var info = check.Value;
        var message = info.UpdateAvailable
            ? $"nova versão disponível: {info.LatestVersion} (instalada: {info.CurrentVersion}). Use 'self-update --apply'."
            : $"já está na versão mais recente ({info.CurrentVersion}).";
        var items = new List<CliItem>
        {
            new("check", null, "WinProvision", "WinProvision", info.CurrentVersion, info.LatestVersion,
                info.UpdateAvailable ? "update-available" : "up-to-date", null),
        };
        return Emit(cli, command, ExitCodes.Success, StatusName(OperationStatus.Success), message, items);
    }

    /// <summary>
    /// Backup: <c>backup local|gist &lt;ação&gt;</c>. O token do GitHub fica no DPAPI e nunca aparece na saída.
    /// </summary>
    private async Task<int> BackupAsync(CliArguments cli, CancellationToken ct)
    {
        var command = $"backup {cli.Subcommand}";
        if (services is not { Backup: { } backup, GitHubAuth: { } auth, Gists: { } gists })
        {
            return Emit(cli, command, ExitCodes.Failure, StatusFor(ExitCodes.Failure), null, null,
                [new CliFailure("backup", nameof(OperationErrorCode.ProviderUnavailable), "backup indisponível.")]);
        }

        var slot = cli.Value("slot") is { } raw ? int.Parse(raw, CultureInfo.InvariantCulture) : 0;
        switch (cli.Subcommand)
        {
            case "local push":
                return EmitBackup(cli, command, "local", await backup.LocalBackupAsync(ct));
            case "local list":
            {
                var listed = await backup.ListLocalBackupsAsync(ct);
                if (!listed.IsSuccess || listed.Value is null)
                    return EmitBackup(cli, command, "local", listed);

                return EmitItems(cli, command, listed.Value
                    .Select(file => new CliItem("local-backup", null, file.Name, null, null, null, "saved",
                        $"{file.CreatedAt:yyyy-MM-dd HH:mm} UTC · {file.SizeBytes} bytes"))
                    .ToList());
            }
            case "local status":
            case "gist status":
            {
                var state = await auth.GetStateAsync(ct);
                if (!state.IsSuccess)
                    return EmitBackup(cli, command, "estado", state);

                var signedIn = state.Value == GitHubAuthState.SignedIn;
                var login = signedIn ? (await auth.GetProfileAsync(cancellationToken: ct)).Value?.Login : null;
                return EmitItems(cli, command,
                [
                    new("login", null, login ?? "github", null, null, null, signedIn ? "logged-in" : "logged-out", null),
                    new("local", null, await backup.LocalDirectoryAsync(ct), null, null, null, "directory", null),
                ]);
            }
            case "gist login":
            {
                var code = await auth.BeginSignInAsync(ct);
                if (!code.IsSuccess || code.Value is null)
                    return EmitBackup(cli, command, "GitHub", code);

                stderr.WriteLine($"Abra {code.Value.VerificationUri.AbsoluteUri} e digite o código {code.Value.UserCode}");
                Process.Start(new ProcessStartInfo(code.Value.VerificationUri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
                var user = await auth.CompleteSignInAsync(code.Value, ct);
                return EmitBackup(cli, command, "GitHub", user.IsSuccess
                    ? OperationResult.Ok($"login concluído na conta '{user.Value!.Login}'.")
                    : user);
            }
            case "gist logout":
            {
                var removed = await auth.SignOutAsync(ct);
                return EmitBackup(cli, command, "GitHub", removed.IsSuccess
                    ? OperationResult.Ok("login removido deste computador; os Gists não foram apagados.")
                    : removed);
            }
            case "gist list":
            {
                var listed = await gists.ListSlotsAsync(ct);
                if (!listed.IsSuccess || listed.Value is null)
                    return EmitBackup(cli, command, "Gist", listed);

                return EmitItems(cli, command, listed.Value
                    .Select(item => new CliItem("gist-backup", null, item.Name, null, null, null, "remote",
                        $"slot {item.SlotNumber} · {item.Kind} · {item.UpdatedAt:yyyy-MM-dd HH:mm} UTC · {item.SizeBytes} bytes"))
                    .ToList());
            }
            case "gist push":
                return EmitBackup(cli, command, "Gist",
                    slot > 0 ? await gists.UpdateSlotAsync(slot, ct)
                    : cli.Value("name") is { } name ? await gists.CreateBackupAsync(name, GistBackupKind.Full, ct)
                    : await backup.CloudBackupAsync(ct));
            case "gist delete":
                return EmitBackup(cli, command, "Gist", await gists.DeleteSlotAsync(slot, ct));
            default:
                return await PullGistBackupAsync(cli, command, slot, backup, gists, ct);
        }
    }

    /// <summary>
    /// Restaura as configurações do slot e grava a coleção como <c>.ubundle</c>; a instalação segue por <c>import</c>.
    /// </summary>
    private async Task<int> PullGistBackupAsync(CliArguments cli, string command, int slot, IBackupService backup,
        IGistBackupService gists, CancellationToken ct)
    {
        var restored = await gists.RestoreSlotAsync(slot, ct);
        if (!restored.IsSuccess || restored.Value is null)
            return EmitBackup(cli, command, "Gist", restored);

        var settingsNote = restored.Value.SettingsJson is null ? "" : "configurações restauradas. ";
        if (restored.Value.PackagesJson is not { } packagesJson)
            return EmitBackup(cli, command, "Gist", OperationResult.Ok(settingsNote.Trim()));

        var directory = await backup.LocalDirectoryAsync(ct);
        var path = Path.Combine(directory, $"slot {slot} (nuvem).ubundle");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(path, packagesJson, ct);
        return Emit(cli, command, ExitCodes.Success, StatusName(OperationStatus.Success),
            $"{settingsNote}Para instalar os programas: winprovision import \"{path}\".",
            [new("restore", null, "packages", null, null, null, "saved", path)]);
    }

    private int EmitItems(CliArguments cli, string command, IReadOnlyList<CliItem> items) =>
        Emit(cli, command, ExitCodes.Success, StatusName(OperationStatus.Success), null, [.. items]);

    /// <summary>Resultado de uma ação de backup: a mensagem de sucesso vem do serviço, não um texto genérico.</summary>
    private int EmitBackup(CliArguments cli, string command, string subject, OperationResult result)
    {
        var code = ExitCodes.From(result);
        if (result.IsSuccess)
            return Emit(cli, command, code, StatusName(result.Status), result.Message ?? $"{command} concluído: {subject}.");

        return Emit(cli, command, code, StatusName(result.Status), null, null, [FailureOf(subject, result)]);
    }

    /// <summary>Tarefa informada na linha de comando. O parser já validou o nome antes do despacho.</summary>
    /// <summary>Distribuição LAN (BLOCO-27): peers, serve, send e pull. Toda a lógica de rede fica em <see cref="ILanDistributionService"/>.</summary>
    private async Task<int> LanAsync(CliArguments cli, CancellationToken ct)
    {
        var command = $"lan {cli.Subcommand}";
        var lan = services.Lan;
        if (lan is null)
            return EmitLanFailure(cli, command, OperationErrorCode.ProviderUnavailable, "distribuição LAN indisponível.");

        switch (cli.Subcommand)
        {
            case "peers":
            {
                var found = await lan.DiscoverAsync(ct);
                if (!found.IsSuccess || found.Value is null)
                    return EmitLanFailure(cli, command, found.ErrorCode, found.Message);

                var items = found.Value
                    .Select(peer => new CliItem("peer", null, peer.Info.Fingerprint[..Math.Min(12, peer.Info.Fingerprint.Length)],
                        peer.Info.Alias, null, null, peer.Info.Download ? "seed" : "receive", $"{peer.Address}:{peer.Info.Port}"))
                    .ToList();
                return Emit(cli, command, ExitCodes.Success, StatusName(OperationStatus.Success),
                    $"{items.Count} peer(s) encontrado(s).", items);
            }
            case "serve":
            {
                var port = cli.Value("port") is { } rawPort
                    ? int.Parse(rawPort, CultureInfo.InvariantCulture)
                    : LanProtocol.DefaultPort;
                var served = await lan.ServeAsync(new LanServeRequest(cli.Value("dir") ?? string.Empty, port, cli.Value("pin")),
                    message => stderr.WriteLine(message), ct);
                if (!served.IsSuccess)
                    return EmitLanFailure(cli, command, served.ErrorCode, served.Message);

                return Emit(cli, command, ExitCodes.Success, StatusName(OperationStatus.Success), "servidor LAN encerrado.",
                    [new CliItem("lan", null, "serve", null, null, null, "stopped", $"porta {served.Value}")]);
            }
            case "send":
            {
                var target = cli.Value("to")!;
                var files = SourceFilesOf(cli.Positional(0)!);
                if (files.Count == 0)
                    return EmitLanFailure(cli, command, OperationErrorCode.PackageNotFound, "nenhum arquivo para enviar nesse caminho.");

                var sent = await lan.SendAsync(target, files, cli.Value("pin"), progress: null, ct);
                if (!sent.IsSuccess || sent.Value is null)
                    return EmitLanFailure(cli, command, sent.ErrorCode, sent.Message);

                return Emit(cli, command, ExitCodes.Success, StatusName(OperationStatus.Success), sent.Message,
                    [new CliItem("transfer", null, target, null, null, null, "sent", $"{sent.Value.FilesSent} arquivo(s)")]);
            }
            default:
            {
                var pulled = await lan.PullAsync(cli.Value("from")!, cli.Positional(0)!, cli.Value("out"), cli.Value("pin"), progress: null, ct);
                if (!pulled.IsSuccess || pulled.Value is null)
                    return EmitLanFailure(cli, command, pulled.ErrorCode, pulled.Message);

                return Emit(cli, command, ExitCodes.Success, StatusName(OperationStatus.Success), pulled.Message,
                    [new CliItem("file", null, pulled.Value, Path.GetFileName(pulled.Value), null, null, "verified", null)]);
            }
        }
    }

    /// <summary>Arquivo único, ou os arquivos do primeiro nível de uma pasta (ordem ordinal). Caminho inexistente resulta em lista vazia.</summary>
    private static List<string> SourceFilesOf(string path)
    {
        if (File.Exists(path))
            return [path];
        if (!Directory.Exists(path))
            return [];

        return Directory.EnumerateFiles(path)
            .OrderBy(file => Path.GetFileName(file), StringComparer.Ordinal)
            .ToList();
    }

    private int EmitLanFailure(CliArguments cli, string command, OperationErrorCode code, string? message)
    {
        var text = message ?? "falha na operação LAN.";
        return Emit(cli, command, ExitCodes.Failure, StatusFor(ExitCodes.Failure), text, null,
            [new CliFailure("lan", code.ToString(), text)]);
    }

    private static MaintenanceTaskKind TaskOf(CliArguments cli) =>
        MaintenanceTaskNames.TryParse(cli.Positional(0), out var kind)
            ? kind
            : throw new InvalidOperationException("tarefa de agendamento não validada pelo parser.");

    private static CliItem TaskItem(ScheduledTaskInfo task)
    {
        var registration = task.RegisteredInOs switch
        {
            true => " · registrada no Agendador de Tarefas",
            false => " · não registrada no Agendador de Tarefas",
            null => string.Empty,
        };

        return new CliItem("task", null, MaintenanceTaskNames.Name(task.Kind), null, null, null,
            task.Enabled ? "enabled" : "disabled",
            $"a cada {task.IntervalHours} h{registration}");
    }

    /// <summary>Executa <c>doctor --json</c> em um buffer e devolve o envelope, para ser incluído no pacote de diagnóstico.</summary>
    private async Task<string> DoctorReportAsync(CancellationToken ct)
    {
        var buffer = new StringWriter();
        var doctor = new CliRunner(services, buffer, TextWriter.Null);
        await doctor.RunAsync(["doctor", "--json"], ct);
        return buffer.ToString();
    }

    private static int LinesOf(CliArguments cli) =>
        int.Parse(cli.Value("lines") ?? DefaultLogLines.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    private static LogSeverity? SeverityOf(string? level) => level switch
    {
        "debug" => LogSeverity.Debug,
        "info" => LogSeverity.Info,
        "warning" => LogSeverity.Warning,
        "error" => LogSeverity.Error,
        _ => null,
    };

    private int UnknownSetting(CliArguments cli, string command, string key) =>
        Emit(cli, command, ExitCodes.Usage, StatusName(OperationStatus.Failed), null, null,
            [new CliFailure(key, nameof(OperationErrorCode.InvalidArgument), "chave de configuração desconhecida. Use 'winprovision config list'.")]);

    /// <summary>Uma linha por chave: id = chave, name = valor atual, detail = descrição.</summary>
    private static CliItem SettingItem(SettingDefinition definition, AppSettings settings) =>
        new("setting", null, definition.Key, SettingCatalog.Read(settings, definition), null, null, null, definition.Description);

    private async Task<AggregatedResult<T>> QueryAsync<T>(
        string? source,
        Func<MultiProviderOrchestrator, Task<AggregatedResult<T>>> fanOut,
        Func<IPackageProvider, CancellationToken, Task<OperationResult<IReadOnlyList<T>>>> single,
        CancellationToken ct)
    {
        var providerId = ProviderIdFor(source);
        if (providerId is null)
            return await fanOut(services.Packages);

        var resolved = services.Registry.Resolve(providerId);
        if (!resolved.IsSuccess || resolved.Value is null)
            return new AggregatedResult<T>(Array.Empty<T>(), new List<ProviderFailure> { new(providerId, resolved) });

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(MultiProviderOrchestrator.DefaultProviderTimeout);
        try
        {
            var result = await single(resolved.Value, timeout.Token);
            var failures = result.IsSuccess ? new List<ProviderFailure>() : new List<ProviderFailure> { new(providerId, result) };
            IReadOnlyList<T> values = result.Value ?? Array.Empty<T>();
            return new AggregatedResult<T>(values, failures);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            var timedOut = OperationResult.Fail(OperationErrorCode.Timeout,
                $"'{providerId}' excedeu o limite de {MultiProviderOrchestrator.DefaultProviderTimeout.TotalSeconds:0} s.");
            return new AggregatedResult<T>(Array.Empty<T>(), new List<ProviderFailure> { new(providerId, timedOut) });
        }
    }

    private int EmitOperation(CliArguments cli, string command, string subject, OperationResult result)
    {
        var code = ExitCodes.From(result);
        if (result.IsSuccess)
        {
            var message = result.Status == OperationStatus.NeedsReboot
                ? $"{command} concluído: {subject}. Reinicialização necessária."
                : $"{command} concluído: {subject}.";
            return Emit(cli, command, code, StatusName(result.Status), message);
        }

        return Emit(cli, command, code, StatusName(result.Status), null, null, [FailureOf(subject, result)]);
    }

    private int Emit(
        CliArguments cli,
        string command,
        int exitCode,
        string status,
        string? message,
        List<CliItem>? items = null,
        List<CliFailure>? failures = null)
    {
        var envelope = new CliEnvelope(command, exitCode, status, message,
            items ?? new List<CliItem>(), failures ?? new List<CliFailure>());
        if (cli.Has("json"))
            stdout.WriteLine(JsonSerializer.Serialize(envelope, CliJsonContext.Default.CliEnvelope));
        else
            CliConsoleRenderer.Write(stdout, stderr, envelope);

        return exitCode;
    }

    private ConsoleProgress? ProgressFor(CliArguments cli) =>
        cli.Has("json") ? null : new ConsoleProgress(stderr);

    private async Task<BoundedFileLogger?> OpenPhaseLog(ExecutionPhase phase)
    {
        if (services.LogDirectory is null)
            return null;

        var name = phase switch
        {
            ExecutionPhase.SetupComplete => "setup-complete",
            ExecutionPhase.FirstLogon => "first-logon",
            _ => "interactive",
        };

        try
        {
            Directory.CreateDirectory(services.LogDirectory);
            var limits = (await services.Settings.LoadAsync()).Value?.Logs ?? new LogSettings();
            return new BoundedFileLogger(Path.Combine(services.LogDirectory, $"{name}.log"),
                limits.MaxMegabytes * 1024L * 1024, limits.BackupCount);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            stderr.WriteLine($"aviso: log em arquivo indisponível: {ex.Message}");
            return null;
        }
    }

    private static ExecutionPhase ParsePhase(string value) => value switch
    {
        "setup-complete" => ExecutionPhase.SetupComplete,
        "first-logon" => ExecutionPhase.FirstLogon,
        _ => ExecutionPhase.Interactive,
    };

    private static int LimitOf(CliArguments cli) =>
        int.Parse(cli.Value("limit") ?? DefaultSearchLimit.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    private static bool Same(string? left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static bool Contains(string? text, string fragment) =>
        text is not null && text.Contains(fragment, StringComparison.OrdinalIgnoreCase);

    private static CliItem PackageItem(PackageIdentity identity, string name, string version, string? available) =>
        new("package", identity.ProviderId, identity.PackageId, name, version, available, null, null);

    private static CliItem OperationItem(string id, string providerId, string? name, OperationResult result, string? statusOverride = null) =>
        new("operation", providerId, id, name, null, null, statusOverride ?? StatusName(result.Status), result.Message);

    private static List<CliFailure> FailuresOf<T>(AggregatedResult<T> result) =>
        result.Failures.Select(failure => FailureOf(failure.ProviderId, failure.Result)).ToList();

    private static CliFailure FailureOf(string provider, OperationResult result) =>
        new(provider, result.ErrorCode.ToString(), result.Message ?? "Falha na operação.");

    private static string StatusFor(int exitCode) => exitCode switch
    {
        ExitCodes.Success => "success",
        ExitCodes.RebootRequired => "needs_reboot",
        ExitCodes.AccessDenied => "requires_elevation",
        ExitCodes.Cancelled => "cancelled",
        _ => "failed",
    };

    private static string StatusName(OperationStatus status) => status switch
    {
        OperationStatus.Success => "success",
        OperationStatus.PartialSuccess => "partial",
        OperationStatus.NeedsReboot => "needs_reboot",
        OperationStatus.RequiresElevation => "requires_elevation",
        OperationStatus.Cancelled => "cancelled",
        OperationStatus.Failed => "failed",
        _ => "unknown",
    };

    /// <summary>Progresso em linhas curtas no stderr. Não acumula nada na memória.</summary>
    private sealed class ConsoleProgress(TextWriter writer) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value)
        {
            if (value.Message is { Length: > 0 } message)
                writer.WriteLine($"[{value.Stage}] {message}");
        }
    }
}
