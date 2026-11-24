using WinProvision.Orchestration.Packages.Execution;
using WinProvision.Orchestration.Packages.Fallback;
using WinProvision.Orchestration.Packages.Privilege;
using WinProvision.Orchestration.Packages.Selection;
using WinProvision.Orchestration.Packages.Translation;
using WinProvision.Packages.Contracts;
using Xunit;

namespace WinProvision.Orchestration.Packages.Tests;

public sealed class PackageCoordinatorTests
{
    [Theory]
    [InlineData(true, PackageOperationStarted.No, RawResultDomain.WinGetComStatus, 0x8A150010u)]
    [InlineData(false, PackageOperationStarted.No, RawResultDomain.WinGetComStatus, 0x8A150010u)]
    [InlineData(true, PackageOperationStarted.Unknown, RawResultDomain.WinGetComStatus, 0x8A150010u)]
    [InlineData(true, PackageOperationStarted.Yes, RawResultDomain.WinGetComStatus, 0x8A150010u)]
    [InlineData(true, PackageOperationStarted.No, RawResultDomain.ProcessExitCode, 0x8A150010u)]
    [InlineData(true, PackageOperationStarted.No, RawResultDomain.WinGetComStatus, 0x8A150114u)]
    public async Task Installer_selection_refusal_is_final(
        bool enabled, PackageOperationStarted started, RawResultDomain domain, uint code)
    {
        var com = new PackageModuleRegistration("com", Descriptor(effect: PackageOperationEffect.ChangesState), enabled);
        var cli = new PackageModuleRegistration("cli", Descriptor(effect: PackageOperationEffect.ChangesState));
        var refusal = new PackageOperationResult(PackageResultCategory.NoApplicableInstaller,
            new RawResultCode(domain, 8), ExtendedRawCode: new RawResultCode(RawResultDomain.HResult, code),
            OperationStarted: started);
        var privilegeFailure = new PackageOperationResult(PackageResultCategory.PrivilegeInsufficient,
            OperationStarted: PackageOperationStarted.No);
        var invoker = new Invoker(new ModuleStub(com, refusal), new ModuleStub(cli, privilegeFailure));
        var execution = new ExecutionPort();
        var coordinator = new PackageCoordinator(new Reader(com, cli), invoker, new Policy(false), execution,
            new PackageFallbackPolicy(), ["com", "cli"]);

        await coordinator.ExecuteAsync(new(PackageOperation.Install, Source: "source.synthetic"),
            null, CancellationToken.None);

        Assert.Equal(new[] { "com" }, invoker.Executions);
        Assert.All(invoker.ExecutionSources, source => Assert.Equal("source.synthetic", source));
        Assert.Equal(0, execution.Requests);
    }

    [Theory]
    [InlineData(true, PackageOperationEffect.ReadOnly, PackageResultCategory.EngineFailure, PackageOperationStarted.Unknown, true)]
    [InlineData(true, PackageOperationEffect.ChangesState, PackageResultCategory.EngineFailure, PackageOperationStarted.No, true)]
    [InlineData(true, PackageOperationEffect.ChangesState, PackageResultCategory.EngineFailure, PackageOperationStarted.Unknown, false)]
    [InlineData(true, PackageOperationEffect.ChangesState, PackageResultCategory.EngineFailure, PackageOperationStarted.Yes, false)]
    [InlineData(true, PackageOperationEffect.ChangesState, PackageResultCategory.InstallerFailure, PackageOperationStarted.No, false)]
    [InlineData(false, PackageOperationEffect.ReadOnly, PackageResultCategory.EngineFailure, PackageOperationStarted.No, false)]
    public async Task Fallback_rechecks_privilege_and_each_registration_is_attempted_at_most_once(
        bool allow, PackageOperationEffect effect, PackageResultCategory category, PackageOperationStarted started, bool shouldFallback)
    {
        var first = new PackageModuleRegistration("opaque-a", Descriptor(effect: effect), allow);
        var second = new PackageModuleRegistration("opaque-b", Descriptor(effect: effect));
        var invoker = new Invoker(new ModuleStub(first, new(category, OperationStarted: started)),
            new ModuleStub(second, new(PackageResultCategory.Success), DynamicRequirement: PackagePrivilegeRequirement.RequiresElevation));
        var execution = new ExecutionPort(invoker.Order);
        var coordinator = new PackageCoordinator(new Reader(first, second), invoker, new Policy(false),
            execution, new PackageFallbackPolicy(), ["opaque-a", "opaque-a", "opaque-b"]);

        PackageCoordinatorResult result = await coordinator.ExecuteAsync(new(PackageOperation.Install), null, CancellationToken.None);

        Assert.Equal(shouldFallback ? "opaque-b" : "opaque-a", result.RegistrationKey);
        Assert.Equal(shouldFallback ? PackageResultCategory.Success : category, result.Result?.Category);
        Assert.Single(invoker.Executions);
        Assert.Equal(shouldFallback ? 1 : 0, execution.Requests);
        Assert.Equal(shouldFallback ? 2 : 1, invoker.Order.Count(step => step == "evaluate"));
        if (shouldFallback && effect == PackageOperationEffect.ChangesState)
            await AssertElevatedFallbackPreservesPrivilegeAsync();
    }

    [Theory]
    [InlineData(PackageOperation.Search)]
    [InlineData(PackageOperation.Install)]
    public async Task A_registration_without_operation_capability_is_skipped_before_execution(PackageOperation operation)
    {
        var unsupported = new PackageModuleRegistration("opaque-a", new(PackageCapability.Packages, []));
        var supported = new PackageModuleRegistration("opaque-b", Descriptor());
        var invoker = new Invoker(new ModuleStub(supported, new(PackageResultCategory.Success)));
        var coordinator = new PackageCoordinator(new Reader(unsupported, supported), invoker, new Policy(false),
            new ExecutionPort(), new PackageFallbackPolicy(), ["opaque-a", "opaque-b"]);

        PackageCoordinatorResult result = await coordinator.ExecuteAsync(new(operation), null, CancellationToken.None);

        Assert.Equal("opaque-b", result.RegistrationKey);
        Assert.Equal(["opaque-b"], invoker.Executions);
    }

    [Fact]
    public async Task Selects_by_configured_priority_and_forwards_progress_and_cancellation()
    {
        var first = Module("opaque-a", PackageResultCategory.EngineFailure, PackageOperationStarted.No);
        var second = Module("opaque-b", PackageResultCategory.Success, PackageOperationStarted.Yes);
        var reader = new Reader(first.Registration, second.Registration);
        var invoker = new Invoker(first, second);
        var coordinator = new PackageCoordinator(reader, invoker, new Policy(false), new ExecutionPort(),
            new PackageFallbackPolicy(), ["opaque-a", "opaque-b"]);
        using var cancellation = new CancellationTokenSource();
        var progress = new Progress<PackageProgress>(_ => { });

        PackageCoordinatorResult result = await coordinator.ExecuteAsync(new(PackageOperation.Search, Query: "synthetic"),
            progress, cancellation.Token);

        Assert.Equal(PackageCoordinatorResultKind.Completed, result.Kind);
        Assert.Equal("opaque-b", result.RegistrationKey);
        Assert.Equal(new[] { "opaque-a", "opaque-b" }, invoker.Executions);
        Assert.Equal(1, reader.Reads);
    }

    [Theory]
    [InlineData(PackageOperation.Search)]
    [InlineData(PackageOperation.Install)]
    public async Task Unsupported_option_skips_registration_without_execution(PackageOperation operation)
    {
        var registration = new PackageModuleRegistration("opaque-a", Descriptor(
            [new OperationOptionDescriptor("supported", false, true, "synthetic") ]));
        var invoker = new Invoker();
        var coordinator = new PackageCoordinator(new Reader(registration), invoker, new Policy(false), new ExecutionPort(),
            new PackageFallbackPolicy(), ["opaque-a"]);

        PackageCoordinatorResult result = await coordinator.ExecuteAsync(new(operation,
            Options: [new PackageOption("other", "x")]), null, CancellationToken.None);

        Assert.Equal(PackageCoordinatorResultKind.NotSupported, result.Kind);
        Assert.Empty(invoker.Order);
    }

    [Theory]
    [InlineData(PackageOperation.Search)]
    [InlineData(PackageOperation.Install)]
    public async Task Required_privilege_is_requested_before_execution(PackageOperation operation)
    {
        var registration = new PackageModuleRegistration("opaque-a", Descriptor(effect: PackageOperationEffect.ChangesState,
            privilege: PackagePrivilegeRequirement.RequiresElevation));
        var invoker = new Invoker(new ModuleStub(registration,
            new PackageOperationResult(PackageResultCategory.Success, OperationStarted: PackageOperationStarted.Yes)));
        var execution = new ExecutionPort(invoker.Order);
        var coordinator = new PackageCoordinator(new Reader(registration), invoker, new Policy(true), execution,
            new PackageFallbackPolicy(), ["opaque-a"]);

        await coordinator.ExecuteAsync(new(operation), null, CancellationToken.None);

        Assert.Equal(new[] { "evaluate", "execute:privileged" }, invoker.Order);
        Assert.Equal(1, execution.Requests);
    }

    [Theory]
    [InlineData(PackageOperation.Search)]
    [InlineData(PackageOperation.Install)]
    public async Task Privilege_failure_after_normal_execution_gets_one_elevated_attempt(PackageOperation operation)
    {
        var registration = new PackageModuleRegistration("opaque-a", Descriptor(
            effect: PackageOperationEffect.ChangesState,
            privilege: PackagePrivilegeRequirement.Unknown));
        var invoker = new Invoker(new ModuleStub(registration,
            new PackageOperationResult(PackageResultCategory.Success, OperationStarted: PackageOperationStarted.Yes),
            [new PackageOperationResult(PackageResultCategory.PrivilegeInsufficient,
                OperationStarted: PackageOperationStarted.No),
             new PackageOperationResult(PackageResultCategory.Success, OperationStarted: PackageOperationStarted.Yes)]));
        var execution = new ExecutionPort(invoker.Order);
        var coordinator = new PackageCoordinator(new Reader(registration), invoker, new Policy(false), execution,
            new PackageFallbackPolicy(), ["opaque-a"]);

        PackageCoordinatorResult result = await coordinator.ExecuteAsync(new(operation), null,
            CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Result?.Category);
        Assert.Equal(new[] { "evaluate", "execute:normal", "execute:privileged" }, invoker.Order);
        Assert.Equal(1, execution.Requests);
        Assert.Single(invoker.Executions);
    }

    [Theory]
    [InlineData(PackageOperationStarted.Unknown)]
    [InlineData(PackageOperationStarted.Yes)]
    public async Task Privilege_failure_with_unknown_start_does_not_request_elevation_again(PackageOperationStarted started)
    {
        var registration = new PackageModuleRegistration("opaque-a", Descriptor(privilege: PackagePrivilegeRequirement.Unknown));
        var invoker = new Invoker(new ModuleStub(registration,
            new PackageOperationResult(PackageResultCategory.PrivilegeInsufficient,
                OperationStarted: started)));
        var execution = new ExecutionPort();
        var coordinator = new PackageCoordinator(new Reader(registration), invoker, new Policy(false), execution,
            new PackageFallbackPolicy(), ["opaque-a"]);

        PackageCoordinatorResult result = await coordinator.ExecuteAsync(new(PackageOperation.Search, Query: "synthetic"),
            null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.PrivilegeInsufficient, result.Result?.Category);
        Assert.Equal(0, execution.Requests);
        Assert.Single(invoker.Executions);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Configured_mutation_policy_serializes_state_changes(bool serialize)
    {
        var registration = new PackageModuleRegistration("opaque-a", Descriptor(
            effect: PackageOperationEffect.ChangesState,
            privilege: PackagePrivilegeRequirement.DoesNotRequireElevation));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var invoker = new BlockingInvoker(registration, entered, release);
        var coordinator = new PackageCoordinator(new Reader(registration), invoker, new Policy(false), new ExecutionPort(),
            new PackageFallbackPolicy(), ["opaque-a"], new PackageMutationConcurrencyPolicy(serializeChanges: serialize));

        Task<PackageCoordinatorResult> first = coordinator.ExecuteAsync(new(PackageOperation.Install), null,
            CancellationToken.None).AsTask();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Task<PackageCoordinatorResult> second = coordinator.ExecuteAsync(new(PackageOperation.Install), null,
            CancellationToken.None).AsTask();
        await Task.Delay(100);
        Assert.Equal(serialize ? 1 : 2, invoker.Started);
        release.SetResult();
        await Task.WhenAll(first, second);
        Assert.Equal(2, invoker.Started);
        Assert.Equal(serialize ? 1 : 2, invoker.MaximumConcurrent);
    }

    [Fact]
    public void Translation_table_covers_every_result_category()
    {
        foreach (PackageResultCategory category in Enum.GetValues<PackageResultCategory>())
        {
            var result = new PackageOperationResult(category);
            (PackageDecision decision, PackageMessageKey messageKey) = PackageResultTranslator.Translate(result.Category);
            Assert.True(Enum.IsDefined(decision));
            Assert.True(Enum.IsDefined(messageKey));
        }
    }

    [Theory]
    [InlineData(2, PackageResultCategory.UnsupportedOption)]
    [InlineData(3, PackageResultCategory.Success)]
    public async Task Version_policy_rejects_an_option_introduced_after_the_engine(
        int major, PackageResultCategory expected)
    {
        var registration = new PackageModuleRegistration("opaque-a", Descriptor(
            [new("option", false, true, "synthetic", SinceVersion: new Version(3, 0))]));
        var invoker = new Invoker(new ModuleStub(registration, new(PackageResultCategory.Success)));
        var coordinator = new PackageCoordinator(new Reader(registration), invoker, new Policy(false), new ExecutionPort(),
            new PackageFallbackPolicy(), ["opaque-a"], engineInformation: new EngineReader(new Version(major, 0)));

        PackageCoordinatorResult result = await coordinator.ExecuteAsync(
            new(PackageOperation.Search, Options: [new("option", "value")]), null, CancellationToken.None);

        Assert.Equal(expected, result.Result?.Category);
        Assert.Equal(major < 3 ? 0 : 1, invoker.Executions.Count);
    }

    [Theory]
    [InlineData(PackagePrivilegeRequirement.ElevatesSelf, PackagePrivilegeRequirement.RequiresElevation, true, 0, true)]
    [InlineData(PackagePrivilegeRequirement.RequiresElevation, PackagePrivilegeRequirement.Unknown, false, 1, false)]
    [InlineData(PackagePrivilegeRequirement.Unknown, PackagePrivilegeRequirement.RequiresElevation, false, 1, false)]
    [InlineData(PackagePrivilegeRequirement.Unknown, PackagePrivilegeRequirement.Unknown, true, 1, false)]
    [InlineData(PackagePrivilegeRequirement.Unknown, PackagePrivilegeRequirement.Unknown, false, 0, false)]
    [InlineData(PackagePrivilegeRequirement.MustNotBeElevated, PackagePrivilegeRequirement.RequiresElevation, false, 0, true)]
    [InlineData(PackagePrivilegeRequirement.DependsOnRequest, PackagePrivilegeRequirement.Unknown, true, 1, false)]
    [InlineData(PackagePrivilegeRequirement.DoesNotRequireElevation, PackagePrivilegeRequirement.Unknown, false, 0, false)]
    public async Task Most_specific_privilege_decision_wins(PackagePrivilegeRequirement dynamicRequirement,
        PackagePrivilegeRequirement declared, bool catalogRequiresElevation, int expectedElevations, bool conflict)
    {
        var registration = new PackageModuleRegistration("opaque-a", Descriptor(privilege: declared));
        var invoker = new Invoker(new ModuleStub(registration, new(PackageResultCategory.Success),
            DynamicRequirement: dynamicRequirement));
        var execution = new ExecutionPort();
        var coordinator = new PackageCoordinator(new Reader(registration), invoker,
            new Policy(catalogRequiresElevation), execution, new PackageFallbackPolicy(), ["opaque-a"]);

        PackageCoordinatorResult result = await coordinator.ExecuteAsync(
            new(PackageOperation.Install), null, CancellationToken.None);

        Assert.Equal(expectedElevations, execution.Requests);
        Assert.Equal(conflict, result.MessageKey == PackageMessageKey.PrivilegeRequirementConflict);
        Assert.Equal(dynamicRequirement == PackagePrivilegeRequirement.MustNotBeElevated
            ? PackageResultCategory.PrivilegeContextProhibited : PackageResultCategory.Success, result.Result?.Category);
    }

    private sealed class EngineReader(Version version) : IPackageEngineInformationReader
    {
        public ValueTask<PackageEngineInformation?> ReadAsync(string registrationKey, PackageEngineTarget? target,
            CancellationToken cancellationToken) => ValueTask.FromResult<PackageEngineInformation?>(new(version));
    }

    [Theory]
    [InlineData(PackageOperationStarted.No)]
    [InlineData(PackageOperationStarted.Unknown)]
    [InlineData(PackageOperationStarted.Yes)]
    public async Task A_failed_elevated_execution_is_never_submitted_twice(PackageOperationStarted started)
    {
        var registration = new PackageModuleRegistration("opaque-a",
            Descriptor(privilege: PackagePrivilegeRequirement.RequiresElevation));
        bool prohibited = started == PackageOperationStarted.Yes;
        var invoker = new Invoker(new ModuleStub(registration, new(PackageResultCategory.Success),
            InstallerElevationProhibited: prohibited));
        var elevatedResult = new PackageOperationResult(PackageResultCategory.PrivilegeInsufficient,
            new(RawResultDomain.HResult, 0x8A150056), OperationStarted: started);
        var execution = new ExecutionPort(responseResult: elevatedResult);
        var coordinator = new PackageCoordinator(new Reader(registration), invoker, new Policy(true),
            execution, new PackageFallbackPolicy(), ["opaque-a"]);

        PackageCoordinatorResult result = await coordinator.ExecuteAsync(new(PackageOperation.Install), null, CancellationToken.None);

        Assert.Equal(prohibited ? elevatedResult with { Category = PackageResultCategory.InstallerFailure } : elevatedResult, result.Result);
        Assert.Equal(1, execution.Requests);
        Assert.Empty(invoker.Executions);
    }

    [Theory]
    [InlineData(PackageMessageKey.ArgumentsRejectedByEngine, PackageResultCategory.UnsupportedOption)]
    [InlineData(PackageMessageKey.PositionalArgumentsMismatch, PackageResultCategory.InvalidRequest)]
    [InlineData(PackageMessageKey.OperationResult, PackageResultCategory.InvalidRequest)]
    public async Task Undated_option_reaches_engine_and_preserves_argument_rejection_code(
        PackageMessageKey diagnostic, PackageResultCategory expected)
    {
        var registration = new PackageModuleRegistration("opaque-a", Descriptor(
            [new("option", false, true, "synthetic")]));
        var raw = new RawResultCode(RawResultDomain.Synthetic, -2);
        var invoker = new Invoker(new ModuleStub(registration,
            new(PackageResultCategory.InvalidRequest, raw, diagnostic)));
        var coordinator = new PackageCoordinator(new Reader(registration), invoker, new Policy(false), new ExecutionPort(),
            new PackageFallbackPolicy(), ["opaque-a"]);

        PackageCoordinatorResult result = await coordinator.ExecuteAsync(
            new(PackageOperation.Search, Options: [new("option", "value")]), null, CancellationToken.None);

        Assert.Single(invoker.Executions);
        Assert.Equal(expected, result.Result?.Category);
        Assert.Equal(raw, result.Result?.RawCode);
    }

    private static ModuleStub Module(string key, PackageResultCategory category, PackageOperationStarted started)
    {
        var registration = new PackageModuleRegistration(key, Descriptor(), AllowInfrastructureFallback: true);
        return new ModuleStub(registration, new PackageOperationResult(category, OperationStarted: started));
    }

    [Theory]
    [InlineData(null, PackageResultCategory.EngineFailure, PackageOperationStarted.No, "opaque-b", 0)]
    [InlineData(29u, PackageResultCategory.EngineFailure, PackageOperationStarted.No, "opaque-b", 0)]
    [InlineData(null, PackageResultCategory.EngineFailure, PackageOperationStarted.Unknown, "opaque-a", 0)]
    [InlineData(29u, PackageResultCategory.EngineFailure, PackageOperationStarted.Unknown, "opaque-a", 0)]
    [InlineData(null, PackageResultCategory.PrivilegeInsufficient, PackageOperationStarted.No, "opaque-a", 1)]
    [InlineData(29u, PackageResultCategory.PrivilegeInsufficient, PackageOperationStarted.No, "opaque-a", 1)]
    [InlineData(null, PackageResultCategory.PrivilegeInsufficient, PackageOperationStarted.Unknown, "opaque-a", 0)]
    [InlineData(29u, PackageResultCategory.PrivilegeInsufficient, PackageOperationStarted.Unknown, "opaque-a", 0)]
    public async Task Native_contract_revision_does_not_change_fallback_or_elevated_resubmission(
        uint? revision, PackageResultCategory category, PackageOperationStarted started, string registration, int elevations)
    {
        var option = new OperationOptionDescriptor("synthetic", false, true, "synthetic",
            NativeContractVersion: revision) { NativeDeclaringContractVersion = revision };
        var first = new PackageModuleRegistration("opaque-a", Descriptor([option], PackageOperationEffect.ChangesState,
            PackagePrivilegeRequirement.Unknown), AllowInfrastructureFallback: true);
        var second = new PackageModuleRegistration("opaque-b", Descriptor([option], PackageOperationEffect.ChangesState));
        var invoker = new Invoker(new ModuleStub(first, new(PackageResultCategory.Success),
            [new(category, OperationStarted: started)]), new ModuleStub(second, new(PackageResultCategory.Success)));
        var execution = new ExecutionPort(invoker.Order);
        var coordinator = new PackageCoordinator(new Reader(first, second), invoker, new Policy(false),
            execution, new PackageFallbackPolicy(), ["opaque-a", "opaque-b"],
            engineInformation: new EngineReader(new Version(1, 0)));

        var request = new PackageOperationRequest(PackageOperation.Install, Options: [new("synthetic", "value")]);
        PackageCoordinatorResult result = await coordinator.ExecuteAsync(request, null, CancellationToken.None);

        Assert.Equal(registration, result.RegistrationKey);
        Assert.Equal(started == PackageOperationStarted.No ? PackageResultCategory.Success : category, result.Result?.Category);
        Assert.Equal(elevations, execution.Requests);
    }

    private static async Task AssertElevatedFallbackPreservesPrivilegeAsync()
    {
        var descriptor = Descriptor(effect: PackageOperationEffect.ChangesState, privilege: PackagePrivilegeRequirement.Unknown);
        var first = new PackageModuleRegistration("opaque-a", descriptor, AllowInfrastructureFallback: true);
        var second = new PackageModuleRegistration("opaque-b", descriptor);
        var invoker = new Invoker(
            new ModuleStub(first, new(PackageResultCategory.Success), DynamicRequirement: PackagePrivilegeRequirement.RequiresElevation),
            new ModuleStub(second, new(PackageResultCategory.Success)));
        var execution = new ExecutionPort(invoker.Order,
            new(PackageResultCategory.EngineFailure, OperationStarted: PackageOperationStarted.No));
        var coordinator = new PackageCoordinator(new Reader(first, second), invoker, new Policy(false),
            execution, new PackageFallbackPolicy(), ["opaque-a", "opaque-b"]);

        PackageCoordinatorResult result = await coordinator.ExecuteAsync(new(PackageOperation.Install), null, CancellationToken.None);

        Assert.Equal("opaque-b", result.RegistrationKey);
        Assert.Empty(invoker.Executions);
        Assert.Equal(2, execution.Requests);
    }

    private static PackageModuleDescriptor Descriptor(IReadOnlyList<OperationOptionDescriptor>? options = null,
        PackageOperationEffect effect = PackageOperationEffect.ReadOnly,
        PackagePrivilegeRequirement privilege = PackagePrivilegeRequirement.DoesNotRequireElevation) => new(PackageCapability.Packages,
        [new PackageOperationDescriptor(PackageOperation.Search, options ?? [], "synthetic", "synthetic",
            Effect: effect, PrivilegeRequirement: privilege),
         new PackageOperationDescriptor(PackageOperation.Install, options ?? [], "synthetic", "synthetic",
            Effect: effect, PrivilegeRequirement: privilege)]);

    private sealed record ModuleStub(PackageModuleRegistration Registration, PackageOperationResult Result,
        IReadOnlyList<PackageOperationResult>? Responses = null,
        PackagePrivilegeRequirement? DynamicRequirement = null, bool InstallerElevationProhibited = false);

    private sealed class Reader(params PackageModuleRegistration[] registrations) : IPackageDescriptorReader
    {
        public int Reads { get; private set; }
        public ValueTask<IReadOnlyList<PackageModuleRegistration>> ReadAsync(PackageOperation operation,
            CancellationToken cancellationToken) { Reads++; return ValueTask.FromResult<IReadOnlyList<PackageModuleRegistration>>(registrations); }
    }

    private sealed class Policy(bool answer) : IPackageScopePolicy
    {
        public ValueTask<bool> RequiresElevationAsync(PackageOperationRequest request, PackageInstallerDescriptor? installer,
            CancellationToken cancellationToken) => ValueTask.FromResult(answer);
    }

    private sealed class ExecutionPort(List<string>? order = null, PackageOperationResult? responseResult = null) : IPackageExecutionPort
    {
        public int Requests { get; private set; }
        public ValueTask<PackageExecutionResponse> ExecuteAsync(PackageExecutionRequest request,
            IProgress<PackageExecutionProgress>? progress, CancellationToken cancellationToken)
        {
            byte[] requestJson = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(request,
                PackageJsonContext.Default.PackageExecutionRequest);
            PackageExecutionRequest incoming = System.Text.Json.JsonSerializer.Deserialize(requestJson,
                PackageJsonContext.Default.PackageExecutionRequest)!;
            Requests++;
            order?.Add("execute:privileged");
            var response = new PackageExecutionResponse(incoming.CorrelationId, responseResult ??
                new PackageOperationResult(PackageResultCategory.Success, OperationStarted: PackageOperationStarted.Yes));
            byte[] responseJson = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(response,
                PackageJsonContext.Default.PackageExecutionResponse);
            return ValueTask.FromResult(System.Text.Json.JsonSerializer.Deserialize(responseJson,
                PackageJsonContext.Default.PackageExecutionResponse)!);
        }
    }

    private sealed class Invoker(params ModuleStub[] modules) : IPackageModuleInvoker
    {
        private readonly Dictionary<string, ModuleStub> _modules = modules.ToDictionary(item => item.Registration.Key);
        private readonly Dictionary<string, int> _executionCount = new(StringComparer.Ordinal);
        public List<string> Calls { get; } = [];
        public List<string> Order { get; } = [];
        public List<string> Executions { get; } = [];
        public List<string?> ExecutionSources { get; } = [];
        public ValueTask<PackageOperationRequirements> EvaluateRequirementsAsync(string registrationKey,
            PackageOperationRequest request, CancellationToken cancellationToken)
        {
            Order.Add("evaluate");
            PackageOperationDescriptor descriptor = _modules[registrationKey].Registration.Descriptor.Operations
                .First(item => item.Operation == request.Operation);
            return ValueTask.FromResult(new PackageOperationRequirements(descriptor.Effect,
                _modules[registrationKey].DynamicRequirement ?? descriptor.PrivilegeRequirement,
                InstallerElevationProhibited: _modules[registrationKey].InstallerElevationProhibited));
        }
        public ValueTask<PackageOperationResult> ExecuteAsync(string registrationKey, PackageOperationRequest request,
            IProgress<PackageProgress>? progress, CancellationToken cancellationToken)
        {
            Order.Add("execute:normal");
            Executions.Add(registrationKey);
            ExecutionSources.Add(request.Source);
            ModuleStub module = _modules[registrationKey];
            int index = _executionCount.GetValueOrDefault(registrationKey);
            _executionCount[registrationKey] = index + 1;
            PackageOperationResult result = module.Responses is { Count: > 0 } responses
                ? responses[Math.Min(index, responses.Count - 1)] : module.Result;
            return ValueTask.FromResult(result);
        }
    }

    private sealed class BlockingInvoker(PackageModuleRegistration registration,
        TaskCompletionSource entered, TaskCompletionSource release) : IPackageModuleInvoker
    {
        private int _started;
        private int _active;
        private int _maximumConcurrent;
        public int Started => _started;
        public int MaximumConcurrent => _maximumConcurrent;
        public ValueTask<PackageOperationRequirements> EvaluateRequirementsAsync(string registrationKey,
            PackageOperationRequest request, CancellationToken cancellationToken)
        {
            PackageOperationDescriptor descriptor = registration.Descriptor.Operations
                .First(item => item.Operation == request.Operation);
            return ValueTask.FromResult(new PackageOperationRequirements(descriptor.Effect,
                descriptor.PrivilegeRequirement));
        }
        public async ValueTask<PackageOperationResult> ExecuteAsync(string registrationKey,
            PackageOperationRequest request, IProgress<PackageProgress>? progress,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _started);
            int active = Interlocked.Increment(ref _active);
            int observed;
            while (active > (observed = _maximumConcurrent)
                && Interlocked.CompareExchange(ref _maximumConcurrent, active, observed) != observed) { }
            entered.TrySetResult();
            if (Started == 1) await release.Task.WaitAsync(cancellationToken);
            Interlocked.Decrement(ref _active);
            return new PackageOperationResult(PackageResultCategory.Success,
                OperationStarted: PackageOperationStarted.Yes);
        }
    }
}
