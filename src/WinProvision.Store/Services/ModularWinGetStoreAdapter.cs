using System.Text.Json;
using System.Security.Principal;
using WinProvision.Adapters.WinGet.Cli.Process;
using WinProvision.Adapters.WinGet.Com;
using WinProvision.Core.Models;
using WinProvision.Core.Services;
using WinProvision.Elevation;
using WinProvision.Modules.WinGet.Cli;
using WinProvision.Modules.WinGet.Com;
using WinProvision.Orchestration.Packages.Execution;
using WinProvision.PackageManagement;
using WinProvision.Orchestration.Packages.Fallback;
using WinProvision.Orchestration.Packages.Privilege;
using WinProvision.Orchestration.Packages.Selection;
using WinProvision.Packages.Contracts;
using WinProvision.Providers.WinGet.Cli.Parsing;

namespace WinProvision.Store.Services;

public sealed class ModularWinGetStoreAdapter
{
    private static readonly Lazy<string> ExpectedWorkerHash = new(() =>
    {
        using Stream? resource = typeof(ModularWinGetStoreAdapter).Assembly
            .GetManifestResourceStream("WinProvision.Store.WorkerSha256");
        if (resource is null) return string.Empty;
        using var reader = new StreamReader(resource);
        return reader.ReadToEnd().Trim();
    });

    internal static string WorkerFingerprint => ExpectedWorkerHash.Value;

    private readonly WinGetComModule _com = new(new WinGetInProcessComApiAdapter());
    private readonly WinGetComModule _updateDiscovery = new(new WinGetInProcessComApiAdapter(selectUpgradeInstallers: true));
    private readonly WinGetCliModule _cli = new(new WinGetProcessAdapter());
    private readonly SemaphoreSlim _mutations = new(1, 1);

#if VALIDATION_HARNESS
    internal async Task ProbeElevationAsync(string scenario, string id, string source, string version, string scope,
        string? installedVersion, Action<string> log)
    {
        EnsureStandardToken();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        string? before = await ObserveInstalledAsync(id, source, timeout.Token);
        log($"before={DescribeObservation(before)}");
        if (scenario == "msi-upgrade")
        {
            if (installedVersion is null || before != installedVersion)
                throw new InvalidOperationException("O inventário não confirmou a versão de origem do MSI.");
            WingetExecutionResult outcome = await MutateAsync(PackageOperation.Upgrade, id, source,
                new PackageInstallOptions(Scope: scope, RequiresElevation: true, Version: version,
                    UninstallPrevious: true, InstallerType: "wix"), log, null, timeout.Token);
            log($"success={outcome.Success} raw={outcome.ExitCode} reason={outcome.FailureReason} verification={outcome.VerificationStatus} elevated={outcome.WasElevated}");
            return;
        }
        if (scenario == "user-uninstall")
        {
            if (before != version) throw new InvalidOperationException("O inventário não confirmou a versão a remover.");
            WingetExecutionResult outcome = await MutateAsync(PackageOperation.Uninstall, id, source,
                new PackageInstallOptions(Scope: scope), log, null, timeout.Token);
            log($"success={outcome.Success} raw={outcome.ExitCode} reason={outcome.FailureReason} verification={outcome.VerificationStatus} elevated={outcome.WasElevated}");
            return;
        }

        bool removal = scenario == "uninstall";
        if (scenario is not ("install" or "uninstall") || (removal ? before != version : before != string.Empty))
            throw new InvalidOperationException("O inventário não confirmou o estado inicial esperado.");
        var request = new PackageOperationRequest(removal ? PackageOperation.Uninstall : PackageOperation.Install,
            PackageId: id, Source: source, Version: removal ? null : version,
            Options: new PackageOption[] { new(removal ? "uninstall-mode" : "install-mode", "Silent"), new("scope", scope) });
        var envelope = new PackageExecutionRequest(Guid.NewGuid(), "com", request);
        PackageExecutionResponse? observed = null;
        var module = new ElevatedComModule(envelope, response => observed = response);
        var result = await module.ExecuteAsync(request, null, timeout.Token);
        log($"category={result.Category} raw={result.RawCode} extended={result.ExtendedRawCode} reason={result.StandardError} started={result.OperationStarted}");
        log($"pid={observed?.WorkerProcessId} token={observed?.WorkerTokenElevated}");
        string? after = await ObserveInstalledAsync(id, source, timeout.Token);
        log($"after={DescribeObservation(after)} verification={WingetCatalogVerification.Evaluate(removal, false,
            result.Category is PackageResultCategory.Success or PackageResultCategory.RebootRequired, version, before, after)}");
    }
#endif

    internal Task<WingetExecutionResult> InstallAsync(string id, Action<string>? log, CancellationToken token,
        PackageInstallOptions options, Action<InstallProgressUpdate>? progress, string source) =>
        MutateAsync(PackageOperation.Install, id, source, options, log, progress, token);

    internal Task<WingetExecutionResult> UpgradeAsync(string id, Action<string>? log, CancellationToken token,
        string source, Action<InstallProgressUpdate>? progress, UpgradablePackage? offered, PackageInstallOptions? options) =>
        MutateAsync(PackageOperation.Upgrade, id, source,
            (options ?? new()) with { Version = options?.Version ?? offered?.AvailableVersion }, log, progress, token);

    internal async Task<List<UpgradablePackage>> InventoryAsync(bool updates, CancellationToken token)
    {
        EnsureStandardToken();
        var session = new Session(updates ? _updateDiscovery : _com, _cli, null, null, null, comOnly: updates);
        PackageCoordinatorResult outcome = await session.RunAsync(new(PackageOperation.List), token).ConfigureAwait(false);
        if (updates)
            WinProvisionLog.Write($"UPDATE STAGE raw provider=WinGet route=com category={outcome.Result?.Category} code={outcome.Result?.RawCode} count={UpdateInventory.Count(outcome.Result?.StructuredData)} sample={UpdateInventory.Sample(outcome.Result?.StructuredData)}");
        if (outcome.Result is not { } result || result.Category is not (PackageResultCategory.Success or PackageResultCategory.PackageNotFound or PackageResultCategory.NothingApplicable or PackageResultCategory.NoApplicableUpgrade))
            throw new InvalidOperationException($"Inventário WinGet: {outcome.Result?.Category} {outcome.Result?.RawCode} {outcome.Result?.StandardError}");
        if (result.Category != PackageResultCategory.Success)
            return [];
        if (outcome.RegistrationKey == "cli")
        {
            if (!WinGetCliUpgradeTableParser.TryParse(result.StandardOutput ?? "", out var rows, false, true))
                throw new InvalidOperationException($"Não foi possível interpretar o inventário WinGet: {result.StandardOutput}");
            return rows.Select(row => new UpgradablePackage
            {
                Id = row.Id, Name = row.Name, Source = row.Source,
                CurrentVersion = row.CurrentVersion, AvailableVersion = row.AvailableVersion
            }).ToList();
        }
        if (result.StructuredData is not { ValueKind: JsonValueKind.Array } data)
            throw new InvalidOperationException("O inventário COM não retornou uma lista.");
        var parsed = UpdateInventory.Parse(data);
        if (updates) WinProvisionLog.Write($"UPDATE STAGE parsed provider=WinGet count={parsed.Count} sample={UpdateInventory.Sample(parsed.Select(row => row.Package))}");
        List<UpgradablePackage> offers = UpdateInventory.Select(parsed, updates);
        if (updates) WinProvisionLog.Write($"UPDATE STAGE offers provider=WinGet count={offers.Count} sample={UpdateInventory.Sample(offers)}");
        return offers;
    }

    private static void EnsureStandardToken()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            throw new InvalidOperationException("Abra a Store sem elevação para executar operações de pacote.");
    }

    internal async Task<WingetExecutionResult> MutateAsync(PackageOperation operation, string id, string? source,
        PackageInstallOptions options, Action<string>? log, Action<InstallProgressUpdate>? progress, CancellationToken token)
    {
        EnsureStandardToken();
        if (operation == PackageOperation.Uninstall && !string.IsNullOrWhiteSpace(options.UninstallArguments))
            return new WingetExecutionResult { ExitCode = 1, Output = "UnsupportedOption: argumentos personalizados de desinstalação." };
        await _mutations.WaitAsync(token).ConfigureAwait(false);
        try
        {
            bool targeted = operation == PackageOperation.Uninstall
                && (options.Version is not null || options.UninstallProductCode is not null);
            if (operation == PackageOperation.Uninstall && !targeted && !options.AllVersions)
            {
                WingetExecutionResult? blocked = await VerifySingleUninstallTargetAsync(id, source, token).ConfigureAwait(false);
                if (blocked is not null)
                {
                    log?.Invoke(blocked.Output);
                    return blocked;
                }
            }
            PackageMatchCriterion[]? filters = options.UninstallProductCode is { } productCode && targeted
                ? [new(PackageSearchField.ProductCode, PackageMatchMode.Exact, productCode)] : null;
            var session = new Session(_com, _cli, options, log, progress, comOnly: targeted);
            var request = new PackageOperationRequest(operation, PackageId: id, Source: source, Version: options.Version, Filters: filters);
            using var beforeTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            beforeTimeout.CancelAfter(TimeSpan.FromSeconds(15));
            string? before = await ObserveInstalledAsync(id, source, beforeTimeout.Token, filters).ConfigureAwait(false);
            PackageCoordinatorResult outcome = await session.RunAsync(request, token).ConfigureAwait(false);
            PackageOperationResult? result = outcome.Result;
            int raw = unchecked((int)(result?.ExtendedRawCode?.Value ?? result?.RawCode?.Value ?? 1));
            string cause = outcome.MessageKey?.ToString() ?? outcome.Kind.ToString();
            string summary = $"categoria={result?.Category.ToString() ?? outcome.Kind.ToString()} rota={session.Route ?? outcome.RegistrationKey ?? "nenhuma"} " +
                $"fonte={session.Source ?? "não informada"} escopo={options.Scope ?? "não solicitado"} " +
                $"iniciada={result?.OperationStarted} fase={session.LastPhase ?? "não informada"} com-execução={session.ComInvoked} pré-verificação-com={session.ComEvaluated} fallback={session.FallbackAttempted} motivo-fallback={session.FallbackReason(result)} rota-elevada={session.WasElevated} " +
                $"decisão-elevação={session.PrivilegeDiagnostic} worker-pid={session.WorkerProcessId} worker-token-elevado={session.WorkerTokenElevated} worker-windows-compatível={session.WorkerWindowsCompatible} worker-windows-win32={session.WorkerWindowsCompatibilityError} token-winget={(session.Route == "cli" && !session.WasElevated ? "padrão herdado" : "não observado")} autoelevação-instalador=não observada " +
                $"bruto=0x{unchecked((uint)raw):X8} status={Code(result?.RawCode)} hresult={Code(result?.ExtendedRawCode)} " +
                $"instalador={Code(result?.InstallerRawCode)} reinício={result?.RebootRequired} causa={cause}";
            bool engineSucceeded = result?.Category is PackageResultCategory.Success or PackageResultCategory.RebootRequired;
            using var observationTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            string? after = targeted
                ? await ObserveTargetProductCodeAsync(options.UninstallProductCode, observationTimeout.Token).ConfigureAwait(false)
                : await ObserveInstalledAsync(id, source, observationTimeout.Token).ConfigureAwait(false);
            OperationVerificationStatus verification = WingetCatalogVerification.Evaluate(
                operation == PackageOperation.Uninstall, operation == PackageOperation.Upgrade,
                engineSucceeded, options.Version, before, after);
            bool notApplicable = operation == PackageOperation.Upgrade && result?.Category is
                PackageResultCategory.NoApplicableUpgrade or PackageResultCategory.NothingApplicable or PackageResultCategory.NoApplicableInstaller;
            bool elevationRefused = result?.RawCode?.Symbol == "ElevationRefused";
            bool policyRejected = result?.RawCode?.Symbol == "ElevationPolicyRejected";
            bool incompatibleScope = InstallerExitCodes.Classify(raw) == WingetFailureReason.IncompatibleScope;
            bool uninstallTargetMismatch = result?.RawCode?.Symbol == "UninstallTargetMismatch";
            if (notApplicable || elevationRefused || policyRejected || incompatibleScope || uninstallTargetMismatch)
                verification = OperationVerificationStatus.NotChecked;
            string comparison = $"Motor: 0x{unchecked((uint)raw):X8} ({result?.Category}). Catálogo composto: antes={DescribeObservation(before)}, depois={DescribeObservation(after)}, alvo={options.Version ?? "não informado"}.";
            string outcomeText = uninstallTargetMismatch ? "Alvo de remoção divergente. Confira o ID, a versão instalada e o ProductCode."
                : policyRejected ? "Elevação bloqueada pela política."
                : incompatibleScope ? "Escopo incompatível. O WinGet recusou operar sobre a instalação de usuário em contexto administrativo." : elevationRefused ? "Elevação recusada." : notApplicable
                ? "Não aplicável. O WinGet recusou a atualização. Use o método do fornecedor ou ignore esta versão."
                : verification == OperationVerificationStatus.Divergent ? "Estado divergente."
                : verification == OperationVerificationStatus.Unconfirmed ? "Estado não confirmado."
                : "";
            log?.Invoke(summary + Environment.NewLine + comparison);
            return new WingetExecutionResult
            {
                Success = engineSucceeded && verification == OperationVerificationStatus.Confirmed,
                VerificationStatus = verification,
                ExitCode = raw, FailureReason = uninstallTargetMismatch ? WingetFailureReason.UninstallTargetMismatch : elevationRefused ? WingetFailureReason.ElevationCanceled : notApplicable ? WingetFailureReason.NoApplicableUpgrade : ModularWinGetInstallerFailure.Classify(operation, result?.Category, raw,
                    result?.InstallerRawCode is { } installer ? unchecked((int)installer.Value) : null),
                Output = string.Join(Environment.NewLine, outcomeText, comparison, summary, result?.StandardOutput, result?.StandardError),
                StandardOutput = result?.StandardOutput ?? "", StandardError = result?.StandardError ?? "",
                InstallerStarted = result is { OperationStarted: not PackageOperationStarted.No },
                RebootRequired = result?.RebootRequired == true, WasElevated = session.WasElevated && !policyRejected && !elevationRefused,
                EffectiveSource = session.Source
            };
        }
        finally { _mutations.Release(); }
    }

    private async Task<WingetExecutionResult?> VerifySingleUninstallTargetAsync(string id, string? source, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        int code;
        try
        {
            // CatalogPackage.InstalledVersion projects one entry even when WinGet's
            // installed inventory contains several. List is a read-only cardinality check.
            var inventory = await _cli.ExecuteAsync(new(PackageOperation.List, PackageId: id, Source: source,
                Options: new PackageOption[] { new("exact", "true"), new("disable-interactivity", "true") }), null, timeout.Token).ConfigureAwait(false);
            code = UninstallInventoryGuard.Check(id, inventory.Category == PackageResultCategory.Success,
                inventory.StandardOutput ?? "");
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { code = UninstallInventoryGuard.UnconfirmedCode; }
        if (code == 0) return null;

        WingetFailureReason reason = code == UninstallInventoryGuard.AmbiguousCode
            ? WingetFailureReason.UninstallTargetAmbiguous : WingetFailureReason.UninstallTargetMismatch;
        return new()
        {
            ExitCode = code,
            FailureReason = reason,
            Output = WingetErrorTranslator.ToMessage(reason, "desinstalar", id)
                + $" Fase=pré-verificação do inventário, iniciada=No, bruto=0x{unchecked((uint)code):X8}."
        };
    }

    private async Task<string?> ObserveTargetProductCodeAsync(string? productCode, CancellationToken token)
    {
        if (!Guid.TryParse(productCode, out Guid product)) return null;
        try
        {
            // A correlated entry can point at a surviving sibling. A source-less
            // lookup by exact product identity reads the local catalog directly.
            var result = await _com.ExecuteAsync(new(PackageOperation.List, Filters:
                new PackageMatchCriterion[] { new(PackageSearchField.ProductCode, PackageMatchMode.Exact, product.ToString("B")) }), null, token).ConfigureAwait(false);
            if (result.Category != PackageResultCategory.Success || result.StructuredData is not { ValueKind: JsonValueKind.Array } data)
                return null;
            var rows = UpdateInventory.Parse(data).Select(row => row.Package).Take(2).ToArray();
            return rows switch
            {
                [] when data.GetArrayLength() == 0 => "",
                [var row] when row.Id.Split('\\') is ["ARP", "Machine" or "User", _, var key]
                    && Guid.TryParse(key, out Guid observed) && observed == product
                    && !string.IsNullOrWhiteSpace(row.CurrentVersion) => row.CurrentVersion,
                _ => null
            };
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return null; }
    }

    private async Task<string?> ObserveInstalledAsync(string id, string? source, CancellationToken token,
        IReadOnlyList<PackageMatchCriterion>? filters = null)
    {
        try
        {
            PackageOperationResult result = await _com.ExecuteAsync(
                new(PackageOperation.List, PackageId: filters is null ? id : null, Source: source, Filters: filters), null, token).ConfigureAwait(false);
            if (result.Category != PackageResultCategory.Success || result.StructuredData is not { ValueKind: JsonValueKind.Array } data)
                return null;
            var matches = UpdateInventory.Parse(data).Select(row => row.Package)
                .Where(package => filters is not null || string.Equals(package.Id, id, StringComparison.OrdinalIgnoreCase))
                .Take(2).ToArray();
            return matches.Length switch
            {
                0 => "",
                1 when string.Equals(matches[0].Id, id, StringComparison.OrdinalIgnoreCase) =>
                    string.IsNullOrWhiteSpace(matches[0].CurrentVersion) ? null : matches[0].CurrentVersion,
                _ => null
            };
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return null; }
        catch (Exception ex)
        {
            WinProvisionLog.Warning(ex, "WinGet.CatalogVerification");
            return null;
        }
    }

    private static string DescribeObservation(string? version) => version switch
    {
        null => "indeterminado",
        "" => "ausente",
        _ => version
    };

    private static string Code(RawResultCode? code) => code is null
        ? "não informado" : $"{code.Domain}:0x{unchecked((uint)code.Value):X8}/{code.Symbol}";

    private sealed class Session(WinGetComModule com, WinGetCliModule cli, PackageInstallOptions? options,
        Action<string>? log, Action<InstallProgressUpdate>? ui, bool comOnly)
        : IPackageDescriptorReader, IPackageModuleInvoker, IPackageScopePolicy, IPackageExecutionPort, IPackageEngineInformationReader
    {
        private bool _comInfrastructureFailure;
        private bool _cliAttempted;
        private PackageOperationResult? _lastCliResult;
        public string? LastPhase { get; private set; }
        public bool ComInvoked { get; private set; }
        public bool ComEvaluated { get; private set; }
        public bool WasElevated { get; private set; }
        public string? PrivilegeDiagnostic { get; private set; }
        private bool _useElevationDefault;
        private bool _pinnedPortable;
        private PackageOperationRequirements? _knownUserRemoval;
        public int? WorkerProcessId { get; private set; }
        public bool? WorkerTokenElevated { get; private set; }
        public bool? WorkerWindowsCompatible { get; private set; }
        public int? WorkerWindowsCompatibilityError { get; private set; }
        public bool FallbackAttempted { get; private set; }
        public string? Route { get; private set; }

        private string? CliOnlyReason(PackageOperation operation) => operation == PackageOperation.Uninstall
            ? options switch
            {
                { Purge: true, AllVersions: true } => "opções-cli:purge,all-versions",
                { Purge: true } => "opção-cli:purge",
                { AllVersions: true } => "opção-cli:all-versions",
                _ => null
            }
            : options switch
            {
                { UninstallPrevious: true } => "opção-cli:uninstall-previous",
                { Locale.Length: > 0 } value when !string.IsNullOrWhiteSpace(value.Locale) => "opção-cli:locale",
                _ => null
            };

        public string FallbackReason(PackageOperationResult? result) =>
            FallbackAttempted ? "infraestrutura-com-indisponível-antes-do-início"
                : WasElevated ? "rota-privilegiada"
                : result?.OperationStarted is PackageOperationStarted.Yes or PackageOperationStarted.Unknown
                    ? "operação-iniciada-ou-início-indeterminado"
                    : result?.Category.ToString() ?? "nenhuma-tentativa";
        public string? Source { get; private set; }

        public async ValueTask<PackageCoordinatorResult> RunAsync(PackageOperationRequest request, CancellationToken token)
        {
            try
            {
                return await new PackageCoordinator(this, this, this, this,
                    new PackageFallbackPolicy(),
                    new[] { "com", "cli" }, engineInformation: this)
                    .ExecuteAsync(request, null, token).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                return new(PackageCoordinatorResultKind.Completed,
                    WinGetStoreFaultBoundary.Classify(exception, token,
                        ComInvoked || _cliAttempted ? PackageOperationStarted.Unknown : PackageOperationStarted.No), Route);
            }
        }

        public ValueTask<IReadOnlyList<PackageModuleRegistration>> ReadAsync(PackageOperation operation, CancellationToken token) =>
            ValueTask.FromResult<IReadOnlyList<PackageModuleRegistration>>(
                comOnly ? new PackageModuleRegistration[] { new("com", com.Descriptor) }
                : CliOnlyReason(operation) is not null
                    ? new PackageModuleRegistration[] { new("cli", cli.Descriptor) }
                    : new PackageModuleRegistration[] { new("com", com.Descriptor, AllowInfrastructureFallback: true), new("cli", cli.Descriptor) });

        public async ValueTask<PackageEngineInformation?> ReadAsync(string key, PackageEngineTarget? target, CancellationToken token) =>
            (await Module(key).ExecuteAsync(new(PackageOperation.Version), null, token).ConfigureAwait(false)).EngineInformation;

        public async ValueTask<PackageOperationRequirements> EvaluateRequirementsAsync(string key,
            PackageOperationRequest request, CancellationToken token)
        {
            Source = request.Source;
            Route = key;
            ComEvaluated |= key == "com";
            LastPhase = "pré-verificação";
            PackageOperationRequirements requirements = await Module(key).EvaluateRequirementsAsync(Build(request, key), token).ConfigureAwait(false);
            if (request.Operation == PackageOperation.Uninstall)
            {
                if (key == "com" && requirements.PrivilegeSource == PackagePrivilegeSource.InstalledPackageScope
                    && requirements.PrivilegeRequirement == PackagePrivilegeRequirement.DoesNotRequireElevation)
                    _knownUserRemoval = requirements;
                else if (key == "cli" && requirements is { FailureCategory: null, PrivilegeRequirement: PackagePrivilegeRequirement.Unknown }
                    && _knownUserRemoval is { } known)
                    requirements = known;
            }
            if (key == "com" && requirements.FailureCategory == PackageResultCategory.EngineFailure)
                _comInfrastructureFailure = true;
            if (requirements.FailureCategory is not null)
                Route = key;
            PrivilegeDiagnostic = $"{requirements.PrivilegeRequirement} causa={requirements.PrivilegeCause ?? "sem prova positiva"} fonte={requirements.PrivilegeSource} elevationProhibited={requirements.InstallerElevationProhibited}";
            _useElevationDefault = requirements.PrivilegeRequirement == PackagePrivilegeRequirement.Unknown;
            _pinnedPortable |= key == "com" && requirements.PrivilegeCause == "portable-pinned-to-user";
            log?.Invoke($"privilégio rota={key} decisão={PrivilegeDiagnostic}");
            if (!_pinnedPortable && options?.RequiresElevation == true && requirements.PrivilegeRequirement == PackagePrivilegeRequirement.Unknown)
                return requirements with { PrivilegeRequirement = PackagePrivilegeRequirement.RequiresElevation };
            return requirements;
        }

        public ValueTask<bool> RequiresElevationAsync(PackageOperationRequest request, PackageInstallerDescriptor? installer,
            CancellationToken token) => ValueTask.FromResult(
                PackageScopeRouting.RequiresElevationForUnknownMutation(request.Operation, _useElevationDefault, _pinnedPortable));

        public ValueTask<PackageOperationResult> ExecuteAsync(string key, PackageOperationRequest request,
            IProgress<PackageProgress>? progress, CancellationToken token) =>
            InvokeAsync(key, Module(key), request, token);

        public async ValueTask<PackageExecutionResponse> ExecuteAsync(PackageExecutionRequest request,
            IProgress<PackageExecutionProgress>? progress, CancellationToken token)
        {
            WasElevated = true;
            bool useCom = request.RegistrationKey == "com";
            IPackageModule module = useCom ? new ElevatedComModule(request, response =>
            {
                WorkerProcessId = response.WorkerProcessId;
                WorkerTokenElevated = response.WorkerTokenElevated;
                WorkerWindowsCompatible = response.WorkerWindowsCompatible;
                WorkerWindowsCompatibilityError = response.WorkerWindowsCompatibilityError;
            }) : new WinGetCliModule(new ElevatorProcess());
            try
            {
                PackageOperationResult result = await InvokeAsync(request.RegistrationKey, module,
                    request.Operation, token, elevated: true).ConfigureAwait(false);
                return new(request.CorrelationId, result, WorkerProcessId, WorkerTokenElevated,
                    WorkerWindowsCompatible, WorkerWindowsCompatibilityError);
            }
            catch (ElevationRefusedException exception)
            {
                return new(request.CorrelationId, exception.Result.Status == ElevationStatus.Rejected
                    ? PolicyRejected(exception.Result) : Refused(exception.Result));
            }
        }

        private IPackageModule Module(string key) => key == "com" ? com : cli;

        private async ValueTask<PackageOperationResult> InvokeAsync(string key, IPackageModule module,
            PackageOperationRequest request, CancellationToken token, bool elevated = false)
        {
            bool isCom = key == "com";
            if (!isCom && _cliAttempted && !elevated && _lastCliResult is { } previous)
                return previous;
            bool fallback = !isCom && _comInfrastructureFailure;
            FallbackAttempted |= fallback;
            Route = key;
            LastPhase = "preparação";
            ComInvoked |= isCom;
            if (!isCom) _cliAttempted = true;
            WingetMethod method = isCom ? WingetMethod.ComApi : WingetMethod.WingetExe;
            log?.Invoke(isCom ? "API COM" : fallback ? $"fallback para winget.exe: {FallbackReason(null)}" : CliOnlyReason(request.Operation) ?? "winget.exe");
            ui?.Invoke(new(InstallProgressPhase.Preparing, Method: method, IsFallback: fallback));
            var callback = new WinGetStoreFaultBoundary();
            PackageOperationResult result = await module.ExecuteAsync(Build(request, key), new InlineProgress<PackageProgress>(update => callback.Report(() =>
            {
                if (update.RawMessage is { Length: > 0 } line) log?.Invoke(line);
                if (update.Phase is PackageProgressPhase.Download or PackageProgressPhase.Install)
                {
                    LastPhase = update.Phase == PackageProgressPhase.Install && request.Operation == PackageOperation.Uninstall
                        ? nameof(PackageOperation.Uninstall) : update.Phase.ToString();
                    ui?.Invoke(new(update.Phase == PackageProgressPhase.Download
                        ? InstallProgressPhase.Downloading : InstallProgressPhase.Installing,
                        update.Percentage, method, fallback));
                }
            })), token).ConfigureAwait(false);
            result = callback.Complete(result, token);
            if (isCom)
            {
                _comInfrastructureFailure = result.Category == PackageResultCategory.EngineFailure
                    && result.OperationStarted == PackageOperationStarted.No;
            }
            else
                _lastCliResult = result;
            return result;
        }

        private PackageOperationRequest Build(PackageOperationRequest request, string key)
        {
            bool isCom = key == "com";
            if (options is null && !isCom && request.Operation is (PackageOperation.List or PackageOperation.Upgrade))
                return request with { Options = new PackageOption[] { new("disable-interactivity", "true") } };
            if (options is null)
                return request;

            var flags = new List<PackageOption>();
            void Set(string name, string? value) { if (!string.IsNullOrWhiteSpace(value)) flags.Add(new(name, value)); }
            bool uninstall = request.Operation == PackageOperation.Uninstall;
            if (isCom)
            {
                Set(uninstall ? "uninstall-mode" : "install-mode", options.Interactive ? "Interactive" : "Silent");
                Set("scope", _pinnedPortable ? "User" : options.Scope?.Equals("machine", StringComparison.OrdinalIgnoreCase) == true ? "System" : options.Scope);
            }
            else
            {
                Set("exact", "true");
                Set(options.Interactive ? "interactive" : "silent", "true");
                Set("scope", _pinnedPortable ? "user" : options.Scope);
            }
            if (!isCom && uninstall)
            {
                if (options.Purge) Set("purge", "true");
                if (options.AllVersions) Set("all-versions", "true");
            }
            if (!uninstall)
            {
                Set("architecture", options.Architecture);
                Set("location", options.InstallLocation);
                Set("installer-type", options.InstallerType);
                Set("locale", options.Locale);
                Set(isCom ? "additional-installer-arguments" : "custom",
                    request.Operation == PackageOperation.Upgrade ? options.UpdateArguments ?? options.CustomArguments : options.CustomArguments);
                Set(isCom ? "replacement-installer-arguments" : "override", options.OverrideArguments);
                if (options.IgnoreSecurityHash) Set(isCom ? "allow-hash-mismatch" : "ignore-security-hash", "true");
                if (!isCom && options.UninstallPrevious) Set("uninstall-previous", "true");
            }
            return request with { Options = flags };
        }
    }

    private sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }


    private sealed class ElevatedComModule(PackageExecutionRequest envelope, Action<PackageExecutionResponse> observeWorker) : IPackageModule
    {
        public PackageModuleDescriptor Descriptor => throw new NotSupportedException();

        public async ValueTask<PackageOperationResult> ExecuteAsync(PackageOperationRequest request,
            IProgress<PackageProgress>? progress, CancellationToken token)
        {
            string path = Path.Combine(AppContext.BaseDirectory, "winget-worker", "WinProvision.WinGet.Worker.exe");
            if (!File.Exists(path))
                return new(PackageResultCategory.EngineFailure,
                    new(RawResultDomain.HResult, 0x80070002), OperationStarted: PackageOperationStarted.No);

            string payload = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(
                envelope with { Operation = request }, PackageJsonContext.Default.PackageExecutionRequest));
            var command = new ElevatedCommand(path, new[] { payload }, ElevationCategory.PackageManager,
                expectedSha256: ExpectedWorkerHash.Value);
            const string progressPrefix = "WINPROVISION_PROGRESS ";
            const string resultPrefix = "WINPROVISION_RESULT ";
            ElevationResult execution = await ElevationRuntime.Current.RunAsync(command,
                new InlineProgress<string>(line =>
                {
                    if (line.StartsWith(progressPrefix, StringComparison.Ordinal))
                    {
                        var update = DeserializeFrame(line[progressPrefix.Length..],
                            PackageJsonContext.Default.PackageExecutionProgress);
                        if (update?.CorrelationId == envelope.CorrelationId)
                            progress?.Report(update.Progress);
                    }
                }), token).ConfigureAwait(false);

            if (execution.Status == ElevationStatus.Rejected) return PolicyRejected(execution);
            if (execution.Status == ElevationStatus.UacCancelled) return Refused(execution);
            if (execution.Status == ElevationStatus.Cancelled)
                throw new OperationCanceledException(execution.Error, token);

            foreach (string line in execution.StandardOutput.Split('\n', StringSplitOptions.TrimEntries))
            {
                if (!line.StartsWith(resultPrefix, StringComparison.Ordinal)) continue;
                var response = DeserializeFrame(line[resultPrefix.Length..],
                    PackageJsonContext.Default.PackageExecutionResponse);
                if (execution.ExitCode == 0 && response?.CorrelationId == envelope.CorrelationId)
                {
                    observeWorker(response);
                    return response.Result;
                }
            }

            var failure = new PackageOperationResult(PackageResultCategory.InternalFailure,
                execution.ExitCode is { } exit ? new(RawResultDomain.ProcessExitCode, exit) : null,
                StandardError: execution.Error ?? execution.StandardError,
                OperationStarted: execution.Status == ElevationStatus.HelperError
                    ? PackageOperationStarted.No : PackageOperationStarted.Unknown);
            observeWorker(new(envelope.CorrelationId, failure, execution.ChildProcessId, execution.ChildTokenElevation));
            return failure;
        }

        private static T? DeserializeFrame<T>(string json, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type)
            where T : class
        {
            try { return JsonSerializer.Deserialize(json, type); }
            catch (JsonException) { return null; }
        }
    }

    private static PackageOperationResult Refused(ElevationResult result) =>
        new(PackageResultCategory.Cancelled,
            result.ExitCode is { } code ? new(RawResultDomain.ProcessExitCode, code, "ElevationRefused")
                : new(RawResultDomain.HResult, 0x800704C7, "ElevationRefused"),
            StandardError: result.Error, OperationStarted: PackageOperationStarted.No);

    private static PackageOperationResult PolicyRejected(ElevationResult result) =>
        new(PackageResultCategory.PolicyBlocked,
            new(RawResultDomain.Synthetic, result.ExitCode ?? 1625, "ElevationPolicyRejected"),
            StandardError: result.Error, OperationStarted: PackageOperationStarted.No);

    private sealed class ElevationRefusedException(ElevationResult result) : OperationCanceledException
    {
        public ElevationResult Result { get; } = result;
    }

    private sealed class ElevatorProcess : ICommandProcessPort
    {
        public async ValueTask<ProcessCommandResult> RunAsync(IReadOnlyList<string> arguments, string? structuredOutputPath,
            StructuredOutputKind structuredOutputKind, IProgress<ProcessCommandProgress>? progress, CancellationToken token,
            JsonElement? inputData = null)
        {
            string path = WinGetInstalledCli.ResolveForElevation() ?? throw new InvalidOperationException("winget.exe indisponível.");
            var command = new ElevatedCommand(path, arguments, ElevationCategory.PackageManager);
            ElevationResult result = await ElevationRuntime.Current.RunAsync(command,
                new InlineProgress<string>(line => progress?.Report(new ProcessCommandProgress(line, null))), token).ConfigureAwait(false);
            if (result.Status is ElevationStatus.UacCancelled or ElevationStatus.Rejected) throw new ElevationRefusedException(result);
            if (result.Status == ElevationStatus.Cancelled)
                throw new OperationCanceledException(result.Error, token);
            return new(result.ExitCode ?? throw new InvalidOperationException(result.Error ?? result.Status.ToString()),
                result.StandardOutput, result.StandardError);
        }
    }
}
