using WinProvision.Core.Storage;
using WinProvision.Core.Elevation;
using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Core.Process;
using WinProvision.Core.Tools;
using WinProvision.Providers.WinGet.Bootstrap;
using WinProvision.Providers.WinGet.Catalog;
using WinProvision.Providers.WinGet.Installer;
using WinProvision.Providers.WinGet.Interop;
using WinProvision.Providers.WinGet.Inventory;
using WinProvision.Providers.WinGet.Orchestrator;
using Xunit;

namespace WinProvision.Providers.Tests;

public sealed class WinGetInstallerOrchestratorTests
{
    private const string PingetPath = @"C:\fake\Tools\pinget\pinget.exe";
    private const int BusyExit = 1618;
    private const int RebootExit = 3010;
    private const int NoManifestExit = unchecked((int)0x8A150017);
    private const int RebootToFinishExit = -1978334967; // APPINSTALLER_CLI_ERROR_INSTALL_REBOOT_REQUIRED_TO_FINISH

    private static readonly PackageIdentity Git = new(WinGetOrchestrator.Id, "Git.Git", "winget");

    private static ProcessRunResult Exit(int code) => new(code, string.Empty, string.Empty, TimedOut: false);

    // ---- Installer: pure argument building and exit-code mapping ----

    [Fact]
    public void BuildArgumentsForInstallCarriesVersionScopeAndSilentFlags()
    {
        var args = WinGetInstaller.BuildArguments(
            WinGetInstallAction.Install, Git, PackageScope.User, silent: true, version: "2.45.0", customArguments: "/norestart");

        Assert.Equal(
            ["install", "--id", "Git.Git", "--exact", "--source", "winget", "--version", "2.45.0",
             "--scope", "user", "--silent", "--accept-package-agreements", "--accept-source-agreements",
             "--custom", "/norestart", "--disable-interactivity"],
            args.ToArray());
    }

    [Fact]
    public void BuildArgumentsForUninstallOmitsInstallOnlyFlags()
    {
        var args = WinGetInstaller.BuildArguments(WinGetInstallAction.Uninstall, Git, PackageScope.Machine, silent: false, version: "1.0", customArguments: "/x");

        Assert.Equal(
            ["uninstall", "--id", "Git.Git", "--exact", "--source", "winget", "--scope", "machine", "--interactive", "--accept-source-agreements", "--disable-interactivity"],
            args.ToArray());
    }

    [Fact]
    public void BuildArgumentsForRepairIsMinimal()
    {
        var args = WinGetInstaller.BuildArguments(WinGetInstallAction.Repair, new PackageIdentity(WinGetOrchestrator.Id, "Git.Git"));

        Assert.Equal(["repair", "--id", "Git.Git", "--exact", "--disable-interactivity"], args.ToArray());
    }

    [Theory]
    [InlineData(0, true, false)]
    [InlineData(3010, true, true)]
    [InlineData(1641, true, true)]
    [InlineData(-1978334967, true, true)]   // REBOOT_REQUIRED_TO_FINISH
    [InlineData(1618, false, false)]        // MSI busy
    [InlineData(-1978334974, false, false)] // INSTALL_IN_PROGRESS
    [InlineData(NoManifestExit, false, false)]
    [InlineData(5, false, false)]
    public void MapOutcomeTranslatesExitCodes(int exitCode, bool expectSuccessOrReboot, bool expectReboot)
    {
        var result = WinGetInstaller.MapOutcome(WinGetInstallAction.Install, exitCode, "Git.Git");

        if (expectReboot)
            Assert.Equal(OperationStatus.NeedsReboot, result.Status);
        else if (expectSuccessOrReboot)
            Assert.Equal(OperationStatus.Success, result.Status);
        else
            Assert.Equal(OperationStatus.Failed, result.Status);
    }

    [Fact]
    public void MapOutcomeNamesWinGetCodesAndSetsSpecificErrorCodes()
    {
        Assert.Equal(OperationErrorCode.InstallerLocked, WinGetInstaller.MapOutcome(WinGetInstallAction.Install, BusyExit, "x").ErrorCode);
        Assert.Equal(OperationErrorCode.PackageNotFound, WinGetInstaller.MapOutcome(WinGetInstallAction.Install, NoManifestExit, "x").ErrorCode);
        Assert.Equal(OperationErrorCode.ProcessNonZeroExit, WinGetInstaller.MapOutcome(WinGetInstallAction.Install, 12345, "x").ErrorCode);
        Assert.Equal(OperationStatus.RequiresElevation, WinGetInstaller.MapOutcome(WinGetInstallAction.Install, -1978335207, "x").Status);
        Assert.Equal(OperationStatus.Success, WinGetInstaller.MapOutcome(WinGetInstallAction.Install, -1978334963, "x").Status);
        Assert.Equal(OperationStatus.Success, WinGetInstaller.MapOutcome(WinGetInstallAction.Upgrade, -1978335189, "x").Status);

        var unknown = WinGetInstaller.MapOutcome(WinGetInstallAction.Uninstall, 12345, "x");
        Assert.Contains("12345", unknown.Message);
        Assert.Equal(12345, unknown.NativeExitCode);
    }

    // ---- Installer: execution, retry on busy MSI, validation ----

    [Fact]
    public async Task InstallerRetriesOnceAfterMsiBusyAndSucceeds()
    {
        var waits = 0;
        var codes = new Queue<int>([BusyExit, 0]);
        var runner = new FakeProcessRunner(_ => Exit(codes.Dequeue()));
        var installer = new WinGetInstaller(NewClient(runner, aliasPresent: true), _ => { waits++; return Task.CompletedTask; });

        var result = await installer.InstallAsync(new InstallRequest(Git), "winget.exe");

        Assert.Equal(OperationStatus.Success, result.Status);
        Assert.Equal(2, runner.Calls.Count);
        Assert.Equal(1, waits);
    }

    [Fact]
    public async Task InstallerReportsInstallerLockedWhenBusyPersists()
    {
        var waits = 0;
        var runner = new FakeProcessRunner(_ => Exit(BusyExit));
        var installer = new WinGetInstaller(NewClient(runner, aliasPresent: true), _ => { waits++; return Task.CompletedTask; }, lockRetries: 1);

        var result = await installer.InstallAsync(new InstallRequest(Git), "winget.exe");

        Assert.Equal(OperationErrorCode.InstallerLocked, result.ErrorCode);
        Assert.Equal(2, runner.Calls.Count);
        Assert.Equal(1, waits);
    }

    [Fact]
    public async Task InstallerRejectsArgumentsStartingWithDashWithoutRunningProcess()
    {
        var runner = new FakeProcessRunner(_ => Exit(0));
        var installer = new WinGetInstaller(NewClient(runner, aliasPresent: true));

        var result = await installer.UninstallAsync(new UninstallRequest(new PackageIdentity(WinGetOrchestrator.Id, "--all")), "winget.exe");

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
        Assert.Empty(runner.Calls);
    }

    // ---- Orchestrator: routing, fallback, SYSTEM, cache ----

    [Fact]
    public async Task UserContextUsesRegisteredWinGetAlias()
    {
        var runner = new FakeProcessRunner(_ => Exit(0));
        var files = new FakeWinGetFiles();
        files.ExistingFiles.Add(files.WinGetAlias);
        var orchestrator = NewOrchestrator(runner, files, PrivilegeLevel.Administrator, pinget: null);

        var result = await orchestrator.InstallAsync(new InstallRequest(Git));

        Assert.Equal(OperationStatus.Success, result.Status);
        var install = Assert.Single(runner.Calls, c => c.Arguments.Contains("install"));
        Assert.Equal(files.WinGetAlias, install.FileName);
    }

    [Fact]
    public async Task UserContextFallsBackToPingetWhenAliasIsMissing()
    {
        var runner = new FakeProcessRunner(_ => Exit(0));
        var orchestrator = NewOrchestrator(runner, new FakeWinGetFiles(), PrivilegeLevel.StandardUser, pinget: PingetPath);

        var result = await orchestrator.InstallAsync(new InstallRequest(Git));

        Assert.Equal(OperationStatus.Success, result.Status);
        var install = Assert.Single(runner.Calls, c => c.Arguments.Contains("install"));
        Assert.Equal(PingetPath, install.FileName);
    }

    [Fact]
    public async Task SystemContextUsesPingetWithMachineScopeByDefault()
    {
        var runner = new FakeProcessRunner(_ => Exit(0));
        var orchestrator = NewOrchestrator(runner, new FakeWinGetFiles(), PrivilegeLevel.System, pinget: PingetPath);

        var result = await orchestrator.InstallAsync(new InstallRequest(Git));

        Assert.Equal(OperationStatus.Success, result.Status);
        var install = Assert.Single(runner.Calls, c => c.Arguments.Contains("install"));
        Assert.Equal(PingetPath, install.FileName);
        Assert.Contains("--scope", install.Arguments);
        Assert.Equal("machine", install.Arguments.ToList()[install.Arguments.ToList().IndexOf("--scope") + 1]);
    }

    [Fact]
    public async Task SystemContextWithoutPingetFailsWithoutRunningAnything()
    {
        var runner = new FakeProcessRunner(_ => Exit(0));
        var orchestrator = NewOrchestrator(runner, new FakeWinGetFiles(), PrivilegeLevel.System, pinget: null);

        var result = await orchestrator.UpgradeAsync(new InstallRequest(Git));

        Assert.Equal(OperationErrorCode.ProviderUnavailable, result.ErrorCode);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task InstallIsSkippedWhenPackageAlreadySatisfiesRequest()
    {
        var runner = new FakeProcessRunner(_ => Exit(0));
        var files = new FakeWinGetFiles();
        files.ExistingFiles.Add(files.WinGetAlias);
        var orchestrator = NewOrchestrator(runner, files, PrivilegeLevel.Administrator, pinget: null);
        orchestrator.InstalledSnapshot.Store([new InstalledPackage(Git, "Git", "2.45.0")]);

        var result = await orchestrator.InstallAsync(new InstallRequest(Git, Version: "2.45.0"));

        Assert.Equal(OperationStatus.Success, result.Status);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task UninstallReturningRebootCodeMapsToNeedsReboot()
    {
        var runner = new FakeProcessRunner(_ => Exit(RebootExit));
        var files = new FakeWinGetFiles();
        files.ExistingFiles.Add(files.WinGetAlias);
        var orchestrator = NewOrchestrator(runner, files, PrivilegeLevel.Administrator, pinget: null);

        var result = await orchestrator.UninstallAsync(new UninstallRequest(Git));

        Assert.Equal(OperationStatus.NeedsReboot, result.Status);
    }

    [Fact]
    public async Task SuccessfulMutationInvalidatesInstalledSnapshot()
    {
        var runner = new FakeProcessRunner(_ => Exit(RebootToFinishExit));
        var files = new FakeWinGetFiles();
        files.ExistingFiles.Add(files.WinGetAlias);
        var orchestrator = NewOrchestrator(runner, files, PrivilegeLevel.Administrator, pinget: null);
        orchestrator.InstalledSnapshot.Store([]);

        var result = await orchestrator.UpgradeAsync(new InstallRequest(Git));

        Assert.Equal(OperationStatus.NeedsReboot, result.Status);
        Assert.False(orchestrator.InstalledSnapshot.TryGet(out _));
    }

    private sealed class MachineWide(bool value) : IInstallScopeProbe
    {
        public bool IsMachineWide(string packageId, string? displayName) => value;
    }

    private sealed class WrappingElevation : IElevationService
    {
        public Task<OperationResult<ElevatedCommand>> PrepareAsync(
            string fileName, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(new ElevatedCommand("elevator.exe", [fileName, .. arguments])));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task UpgradeAndUninstallOfMachineWidePackagesUseTheElevator(bool machineWide, bool uninstall)
    {
        var runner = new FakeProcessRunner(_ => Exit(0));
        var files = new FakeWinGetFiles();
        files.ExistingFiles.Add(files.WinGetAlias);
        var client = new WinGetClient(runner, new FakeToolLocator(), files);
        var environment = new FakeExecutionEnvironment(PrivilegeLevel.StandardUser);
        var orchestrator = new WinGetOrchestrator(
            client,
            new WinGetBootstrap(client, files, environment),
            new WinGetCatalog(client),
            new WinGetInventory(client, scopes: new MachineWide(machineWide)),
            new WinGetInstaller(client, _ => Task.CompletedTask, elevation: new WrappingElevation()),
            environment);

        var result = uninstall
            ? await orchestrator.UninstallAsync(new UninstallRequest(Git))
            : await orchestrator.UpgradeAsync(new InstallRequest(Git, Scope: PackageScope.Machine));

        Assert.True(result.IsSuccess, result.Message);
        var mutation = runner.Calls[^1];
        Assert.Equal(machineWide, mutation.FileName == "elevator.exe");
        Assert.DoesNotContain("--scope", mutation.Arguments);
    }

    // ---- Helpers ----

    private static WinGetClient NewClient(FakeProcessRunner runner, bool aliasPresent)
    {
        var files = new FakeWinGetFiles();
        if (aliasPresent)
            files.ExistingFiles.Add(files.WinGetAlias);
        return new WinGetClient(runner, new FakeToolLocator(), files);
    }

    private static WinGetOrchestrator NewOrchestrator(
        FakeProcessRunner runner,
        FakeWinGetFiles files,
        PrivilegeLevel privilege,
        string? pinget)
    {
        var tools = new FakeToolLocator();
        if (pinget is not null)
            tools.Tools[WinGetClient.PingetToolName] = OperationResults.Ok(new ToolLocation(WinGetClient.PingetToolName, "1.0", pinget, "abc"));

        var client = new WinGetClient(runner, tools, files);
        var environment = new FakeExecutionEnvironment(privilege);
        return new WinGetOrchestrator(
            client,
            new WinGetBootstrap(client, files, environment),
            new WinGetCatalog(client),
            new WinGetInventory(client),
            new WinGetInstaller(client, _ => Task.CompletedTask),
            environment);
    }
}
