using System.Runtime.InteropServices;
using WinProvision.Adapters.WinGet.Com;
using WinProvision.Orchestration.Packages.Execution;
using WinProvision.Orchestration.Packages.Fallback;
using WinProvision.Orchestration.Packages.Privilege;
using WinProvision.Orchestration.Packages.Selection;
using WinProvision.Packages.Contracts;
using Xunit;

namespace WinProvision.Modules.WinGet.Com.Tests;

public sealed class WinGetComElevatedFallbackTests
{
    private const uint ClassNotRegistered = 0x80040154;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Elevated_activation_failure_preserves_hresult_and_only_uses_allowed_fallback(bool allowFallback)
    {
        var ports = new TestPorts(allowFallback);
        var coordinator = new PackageCoordinator(ports, ports, ports, ports, new PackageFallbackPolicy(),
            ["com", "cli"]);

        PackageCoordinatorResult result = await coordinator.ExecuteAsync(
            new(PackageOperation.Install, PackageId: "package.synthetic"), null, CancellationToken.None);

        Assert.Equal(1, ports.ElevatedCalls);
        PackageOperationResult com = Assert.IsType<PackageOperationResult>(ports.ElevatedResult);
        Assert.Equal(PackageResultCategory.EngineFailure, com.Category);
        Assert.Equal(PackageOperationStarted.No, com.OperationStarted);
        Assert.Equal(new RawResultCode(RawResultDomain.HResult, ClassNotRegistered), com.ExtendedRawCode);
        Assert.Equal(unchecked((int)ClassNotRegistered), com.RawCode?.Value);
        Assert.Equal(allowFallback ? 1 : 0, ports.CliCalls);
        Assert.Equal(allowFallback ? "cli" : "com", result.RegistrationKey);
        Assert.Equal(allowFallback ? PackageResultCategory.Success : PackageResultCategory.EngineFailure, result.Result?.Category);
        if (!allowFallback)
            Assert.Equal(com.ExtendedRawCode, result.Result?.ExtendedRawCode);
    }

    private sealed class TestPorts(bool allowFallback)
        : IPackageDescriptorReader, IPackageModuleInvoker, IPackageScopePolicy, IPackageExecutionPort
    {
        private readonly WinGetComModule _com = new(new FailedActivationAdapter());
        private static readonly PackageModuleDescriptor Cli = new(PackageCapability.Packages,
            [new(PackageOperation.Install, [], "synthetic", "synthetic", Effect: PackageOperationEffect.ChangesState)]);

        public int ElevatedCalls { get; private set; }
        public int CliCalls { get; private set; }
        public PackageOperationResult? ElevatedResult { get; private set; }

        public ValueTask<IReadOnlyList<PackageModuleRegistration>> ReadAsync(PackageOperation operation,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult<IReadOnlyList<PackageModuleRegistration>>(
                [new("com", _com.Descriptor, allowFallback), new("cli", Cli)]);

        public ValueTask<PackageOperationRequirements> EvaluateRequirementsAsync(string registrationKey,
            PackageOperationRequest request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new PackageOperationRequirements(PackageOperationEffect.ChangesState,
                registrationKey == "com" ? PackagePrivilegeRequirement.RequiresElevation : PackagePrivilegeRequirement.DoesNotRequireElevation));

        public ValueTask<bool> RequiresElevationAsync(PackageOperationRequest request, PackageInstallerDescriptor? installer,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult(false);

        public ValueTask<PackageOperationResult> ExecuteAsync(string registrationKey, PackageOperationRequest request,
            IProgress<PackageProgress>? progress, CancellationToken cancellationToken)
        {
            Assert.Equal("cli", registrationKey);
            CliCalls++;
            return ValueTask.FromResult(new PackageOperationResult(PackageResultCategory.Success));
        }

        public async ValueTask<PackageExecutionResponse> ExecuteAsync(PackageExecutionRequest request,
            IProgress<PackageExecutionProgress>? progress, CancellationToken cancellationToken)
        {
            Assert.Equal("com", request.RegistrationKey);
            ElevatedCalls++;
            ElevatedResult = await _com.ExecuteAsync(request.Operation, null, cancellationToken);
            return new(request.CorrelationId, ElevatedResult);
        }
    }

    private sealed class FailedActivationAdapter() : WinGetComApiAdapterBase(new UnregisteredClassActivator());

    private sealed class UnregisteredClassActivator : IWinGetComActivator
    {
        public T Activate<T>(WinGetComClass comClass) where T : class =>
            throw new COMException("synthetic", unchecked((int)ClassNotRegistered));
    }
}
