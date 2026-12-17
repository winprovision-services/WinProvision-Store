using WinProvision.Contracts.Download;
using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Core.Elevation;
using WinProvision.Core.Process;
using WinProvision.Engine.Base;
using WinProvision.Engine.Base.NuGet;
using WinProvision.Providers.Chocolatey.Bootstrap;
using WinProvision.Providers.Chocolatey.Catalog;
using WinProvision.Providers.Chocolatey.Installer;
using WinProvision.Providers.Chocolatey.Interop;
using WinProvision.Providers.Chocolatey.Inventory;
using WinProvision.Providers.Chocolatey.Orchestrator;
using Xunit;

namespace WinProvision.Providers.Tests;

internal sealed class FakeChocolateyFiles : IChocolateyFileProbe
{
    public string InstallDirectory { get; } = Path.Combine("C:", "fake", "ProgramData", "chocolatey");

    public string TempDirectory { get; } = Path.Combine("C:", "fake", "Temp");

    public string ChocoExecutable => Path.Combine(InstallDirectory, "bin", ChocolateyClient.ExecutableName);

    public HashSet<string> ExistingFiles { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> CreatedDirectories { get; } = [];

    public List<string> DeletedDirectories { get; } = [];

    public bool Trusted { get; set; } = true;

    public bool FileExists(string path) => ExistingFiles.Contains(path);

    public bool IsTrustedExecutable(string path) => Trusted;

    public void CreateDirectory(string path) => CreatedDirectories.Add(path);

    public void DeleteDirectoryIfExists(string path) => DeletedDirectories.Add(path);
}

internal sealed class FakeDownloadService(Func<DownloadRequest, OperationResult> handler) : IDownloadService
{
    public List<DownloadRequest> Requests { get; } = [];

    public Task<OperationResult> DownloadAsync(
        DownloadRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Requests.Add(request);
        return Task.FromResult(handler(request));
    }
}

public sealed class ChocolateyTests
{
    private const string ProviderId = ChocolateyIdentity.ProviderId;
    private const int RebootRequired = 3010;

    private static readonly string[] InstallArguments =
        ["install", "git", "--version", "2.47.1", "--params", "/NoDesktopShortcut", "-y", "--no-progress"];

    private static readonly string[] UninstallArguments = ["uninstall", "git", "-y", "--no-progress"];

    private static ProcessRunResult Ok(string stdout = "") => new(0, stdout, string.Empty, TimedOut: false);

    private static ProcessRunResult Exit(int code) => new(code, string.Empty, string.Empty, TimedOut: false);

    private static bool IsPowerShell(ProcessRunOptions options) =>
        options.FileName.EndsWith("powershell.exe", StringComparison.OrdinalIgnoreCase);

    private static ChocolateyPackageSource Package() =>
        new("2.4.3", new Uri("https://community.chocolatey.org/api/v2/package/chocolatey/2.4.3"), new string('a', 64));

    private sealed record Components(
        ChocolateyClient Client,
        ChocolateyBootstrap Bootstrap,
        ChocolateyCatalog Catalog,
        ChocolateyInventory Inventory,
        ChocolateyInstaller Installer,
        ChocolateyOrchestrator Orchestrator);

    private static Components Build(
        FakeChocolateyFiles files,
        FakeProcessRunner runner,
        PrivilegeLevel privilege,
        FakeDownloadService? downloads = null,
        ChocolateyPackageSource? package = null,
        bool interactive = false)
    {
        var env = new FakeExecutionEnvironment(privilege);
        var tools = new FakeToolLocator();
        var client = new ChocolateyClient(runner, files);
        var bootstrap = new ChocolateyBootstrap(client, files, env, downloads ?? new FakeDownloadService(_ => OperationResult.Ok()), package);
        var catalog = new ChocolateyCatalog(client, new NuGetLiteClient(new HttpClient()));
        var inventory = new ChocolateyInventory(client);
        var installer = new ChocolateyInstaller(client, new WinProvisionElevationService(env, tools, () => interactive, new FixedElevationPolicy(), new ElevationCache(runner)));
        var orchestrator = new ChocolateyOrchestrator(bootstrap, catalog, inventory, installer);
        return new Components(client, bootstrap, catalog, inventory, installer, orchestrator);
    }

    [Fact]
    public void ParseListReadsNameAndVersionAndSkipsBlankLines()
    {
        var packages = ChocolateyInventoryParser.ParseList("git|2.47.1\r\n\r\nnodejs.install|22.11.0\r\n");

        Assert.Equal(2, packages.Count);
        Assert.Equal("git", packages[0].Identity.PackageId);
        Assert.Equal("2.47.1", packages[0].InstalledVersion);
        Assert.Equal(ProviderId, packages[1].Identity.ProviderId);
        Assert.Null(packages[1].AvailableVersion);
    }

    [Fact]
    public void ParseOutdatedReadsAvailableVersionAndIgnoresPinFlag()
    {
        var upgrades = ChocolateyInventoryParser.ParseOutdated("git|2.45.1|2.47.1|false\n");

        Assert.Single(upgrades);
        Assert.Equal("2.45.1", upgrades[0].InstalledVersion);
        Assert.Equal("2.47.1", upgrades[0].AvailableVersion);
    }

    [Fact]
    public void ParseLimitOutputSkipsSummaryLines()
    {
        var results = ChocolateyCatalogParser.ParseLimitOutput("git|2.47.1\n2 packages found.\nvscode|1.95.0\n");

        Assert.Equal(2, results.Count);
        Assert.Equal("git", results[0].Name);
        Assert.Equal("1.95.0", results[1].Version);
    }

    [Theory]
    [InlineData(25, "--page-size=25")]
    [InlineData(100, "--page-size=100")]
    [InlineData(1000, null)]
    public async Task SearchNeverAsksChocoForMoreThanItsPageCeiling(int limit, string? expected)
    {
        var files = new FakeChocolateyFiles();
        files.ExistingFiles.Add(files.ChocoExecutable);
        var runner = new FakeProcessRunner(_ => Ok("git|2.47.1\n"));

        var result = await Build(files, runner, PrivilegeLevel.StandardUser).Catalog.SearchAsync("git", limit);

        Assert.True(result.IsSuccess);
        var call = Assert.Single(runner.Calls);
        Assert.Equal(expected, call.Arguments.SingleOrDefault(a => a.StartsWith("--page-size", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ListingsAcceptEnhancedExitCodeTwo()
    {
        var files = new FakeChocolateyFiles();
        files.ExistingFiles.Add(files.ChocoExecutable);
        var runner = new FakeProcessRunner(_ => new ProcessRunResult(2, "git|2.45.1|2.47.1|false\n", string.Empty, TimedOut: false));
        var components = Build(files, runner, PrivilegeLevel.StandardUser);

        var upgrades = await components.Inventory.ListUpgradesAsync();

        Assert.True(upgrades.IsSuccess);
        Assert.Single(upgrades.Value!);
    }

    [Fact]
    public void BuildArgumentsForInstallIncludesVersionParamsAndNonInteractiveFlags()
    {
        var args = ChocolateyInstaller.BuildArguments(
            ChocolateyInstallAction.Install,
            new PackageIdentity(ProviderId, "git"),
            "2.47.1",
            "/NoDesktopShortcut");

        Assert.Equal(InstallArguments, args.ToArray());
    }

    [Fact]
    public void BuildArgumentsForUninstallNeverPassesVersionOrParams()
    {
        var args = ChocolateyInstaller.BuildArguments(
            ChocolateyInstallAction.Uninstall,
            new PackageIdentity(ProviderId, "git"),
            "2.47.1",
            "/X");

        Assert.Equal(UninstallArguments, args.ToArray());
    }

    [Fact]
    public void MapOutcomeTreatsRebootCodeAsRebootRequired()
    {
        var result = ChocolateyInstaller.MapOutcome(ChocolateyInstallAction.Install, RebootRequired, "git");

        Assert.Equal(OperationStatus.NeedsReboot, result.Status);
        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void MapOutcomeReportsNonZeroExitAsFailureWithNativeCode()
    {
        var result = ChocolateyInstaller.MapOutcome(ChocolateyInstallAction.Upgrade, 1, "git");

        Assert.Equal(OperationStatus.Failed, result.Status);
        Assert.Equal(OperationErrorCode.ProcessNonZeroExit, result.ErrorCode);
        Assert.Equal(1, result.NativeExitCode);
    }

    [Fact]
    public async Task UntrustedChocoIsNeverExecuted()
    {
        var files = new FakeChocolateyFiles { Trusted = false };
        files.ExistingFiles.Add(files.ChocoExecutable);
        var runner = new FakeProcessRunner(_ => Ok());
        var components = Build(files, runner, PrivilegeLevel.Administrator);

        var result = await components.Installer.InstallAsync(new InstallRequest(new PackageIdentity(ProviderId, "git")));

        Assert.Equal(OperationErrorCode.ProviderUnavailable, result.ErrorCode);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task InstallerRejectsUserScopeWithoutRunningAnything()
    {
        var files = new FakeChocolateyFiles();
        files.ExistingFiles.Add(files.ChocoExecutable);
        var runner = new FakeProcessRunner(_ => Ok());
        var components = Build(files, runner, PrivilegeLevel.Administrator);

        var result = await components.Installer.InstallAsync(
            new InstallRequest(new PackageIdentity(ProviderId, "git"), Scope: PackageScope.User));

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task InstallerRunsChocoDirectlyWhenAdministrator()
    {
        var files = new FakeChocolateyFiles();
        files.ExistingFiles.Add(files.ChocoExecutable);
        var runner = new FakeProcessRunner(_ => Ok());
        var components = Build(files, runner, PrivilegeLevel.Administrator);

        var result = await components.Installer.InstallAsync(new InstallRequest(new PackageIdentity(ProviderId, "git")));

        Assert.True(result.IsSuccess);
        var call = Assert.Single(runner.Calls);
        Assert.Equal(files.ChocoExecutable, call.FileName);
        Assert.Contains("-y", call.Arguments);
    }

    [Fact]
    public async Task InstallerRequiresElevationForStandardUserOutsideInteractiveSession()
    {
        var files = new FakeChocolateyFiles();
        files.ExistingFiles.Add(files.ChocoExecutable);
        var runner = new FakeProcessRunner(_ => Ok());
        var components = Build(files, runner, PrivilegeLevel.StandardUser, interactive: false);

        var result = await components.Installer.InstallAsync(new InstallRequest(new PackageIdentity(ProviderId, "git")));

        Assert.Equal(OperationStatus.RequiresElevation, result.Status);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task InstallerRequiresGsudoForStandardUserInInteractiveSessionWhenNotVerified()
    {
        var files = new FakeChocolateyFiles();
        files.ExistingFiles.Add(files.ChocoExecutable);
        var runner = new FakeProcessRunner(_ => Ok());
        var components = Build(files, runner, PrivilegeLevel.StandardUser, interactive: true);

        var result = await components.Installer.InstallAsync(new InstallRequest(new PackageIdentity(ProviderId, "git")));

        Assert.Equal(OperationStatus.RequiresElevation, result.Status);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task BootstrapIsNoOpWhenChocolateyIsAlreadyPresent()
    {
        var files = new FakeChocolateyFiles();
        files.ExistingFiles.Add(files.ChocoExecutable);
        var runner = new FakeProcessRunner(_ => Ok());
        var downloads = new FakeDownloadService(_ => OperationResult.Ok());
        var components = Build(files, runner, PrivilegeLevel.Administrator, downloads, Package());

        var result = await components.Bootstrap.EnsureReadyAsync();

        Assert.True(result.IsSuccess);
        Assert.Empty(downloads.Requests);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task BootstrapRefusesToProvisionForStandardUser()
    {
        var files = new FakeChocolateyFiles();
        var runner = new FakeProcessRunner(_ => Ok());
        var downloads = new FakeDownloadService(_ => OperationResult.Ok());
        var components = Build(files, runner, PrivilegeLevel.StandardUser, downloads, Package());

        var result = await components.Bootstrap.EnsureReadyAsync();

        Assert.Equal(OperationStatus.RequiresElevation, result.Status);
        Assert.Empty(downloads.Requests);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task BootstrapFailsWhenNoVerifiedPackageIsConfigured()
    {
        var files = new FakeChocolateyFiles();
        var runner = new FakeProcessRunner(_ => Ok());
        var downloads = new FakeDownloadService(_ => OperationResult.Ok());
        var components = Build(files, runner, PrivilegeLevel.Administrator, downloads, package: null);

        var result = await components.Bootstrap.EnsureReadyAsync();

        Assert.Equal(OperationErrorCode.ProviderUnavailable, result.ErrorCode);
        Assert.Empty(downloads.Requests);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task BootstrapDownloadsWithPinnedHashAndInstallsWhenMissing()
    {
        var files = new FakeChocolateyFiles();
        var runner = new FakeProcessRunner(_ =>
        {
            files.ExistingFiles.Add(files.ChocoExecutable); // the nupkg script lays choco.exe down
            return Ok();
        });
        var downloads = new FakeDownloadService(_ => OperationResult.Ok());
        var package = Package();
        var components = Build(files, runner, PrivilegeLevel.Administrator, downloads, package);

        var result = await components.Bootstrap.EnsureReadyAsync();

        Assert.True(result.IsSuccess);
        var request = Assert.Single(downloads.Requests);
        Assert.Equal(package.ExpectedSha256, request.ExpectedSha256);
        Assert.Equal(package.Source, request.Source);
        var call = Assert.Single(runner.Calls);
        Assert.True(IsPowerShell(call));
        Assert.NotNull(call.EnvironmentVariables);
        Assert.Contains("WINPROVISION_CHOCO_NUPKG", call.EnvironmentVariables!.Keys);
    }

    [Fact]
    public async Task BootstrapFailsWhenInstallScriptDoesNotProduceChoco()
    {
        var files = new FakeChocolateyFiles();
        var runner = new FakeProcessRunner(_ => Exit(1));
        var downloads = new FakeDownloadService(_ => OperationResult.Ok());
        var components = Build(files, runner, PrivilegeLevel.Administrator, downloads, Package());

        var result = await components.Bootstrap.EnsureReadyAsync();

        Assert.Equal(OperationErrorCode.ProviderUnavailable, result.ErrorCode);
        Assert.Equal(1, result.NativeExitCode);
    }

    [Fact]
    public async Task CheckHealthReportsHealthyWhenChocoIsPresent()
    {
        var files = new FakeChocolateyFiles();
        files.ExistingFiles.Add(files.ChocoExecutable);
        var components = Build(files, new FakeProcessRunner(_ => Ok()), PrivilegeLevel.Administrator);

        var health = await components.Orchestrator.CheckHealthAsync();

        Assert.True(health.Value);
        Assert.Equal(ProviderHealth.Healthy, components.Orchestrator.Health);
    }

    [Fact]
    public async Task InstallSkipsPackageThatIsAlreadyInstalled()
    {
        var files = new FakeChocolateyFiles();
        files.ExistingFiles.Add(files.ChocoExecutable);
        var runner = new FakeProcessRunner(o => o.Arguments[0] == "list" ? Ok("git|2.47.1\n") : Exit(99));
        var components = Build(files, runner, PrivilegeLevel.Administrator);

        var result = await components.Orchestrator.InstallAsync(new InstallRequest(new PackageIdentity(ProviderId, "git")));

        Assert.True(result.IsSuccess);
        var call = Assert.Single(runner.Calls);
        Assert.Equal("list", call.Arguments[0]);
    }

    [Fact]
    public async Task InstallProvisionsChocolateyAutomaticallyBeforeInstalling()
    {
        var files = new FakeChocolateyFiles();
        var runner = new FakeProcessRunner(o =>
        {
            if (IsPowerShell(o))
            {
                files.ExistingFiles.Add(files.ChocoExecutable);
                return Ok();
            }

            return Ok();
        });
        var downloads = new FakeDownloadService(_ => OperationResult.Ok());
        var components = Build(files, runner, PrivilegeLevel.Administrator, downloads, Package());

        var result = await components.Orchestrator.InstallAsync(new InstallRequest(new PackageIdentity(ProviderId, "git")));

        Assert.True(result.IsSuccess);
        Assert.Single(downloads.Requests);
        Assert.Contains(runner.Calls, o => o.Arguments.Count > 0 && o.Arguments[0] == "install");
    }

    [Fact]
    public async Task OrchestratorRejectsRequestsForAnotherProvider()
    {
        var files = new FakeChocolateyFiles();
        files.ExistingFiles.Add(files.ChocoExecutable);
        var runner = new FakeProcessRunner(_ => Ok());
        var components = Build(files, runner, PrivilegeLevel.Administrator);

        var result = await components.Orchestrator.UninstallAsync(
            new UninstallRequest(new PackageIdentity("winget", "Git.Git")));

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
        Assert.Empty(runner.Calls);
    }
}

internal sealed class FixedElevationPolicy : IElevationPolicyProvider
{
    public Task<ElevationPolicy> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(new ElevationPolicy());
}

public sealed class ChocolateyCustomPathTests
{
    private const string Custom = @"D:\Tools\choco\choco.exe";

    private static (ChocolateyClient Client, FakeChocolateyFiles Files) Build()
    {
        var files = new FakeChocolateyFiles();
        files.ExistingFiles.Add(files.ChocoExecutable);
        files.ExistingFiles.Add(Custom);
        return (new ChocolateyClient(new FakeProcessRunner(_ => new ProcessRunResult(0, "", "", false)), files) { CustomExecutable = () => Custom }, files);
    }

    [Fact]
    public void TrustedCustomPathWins()
    {
        var (client, _) = Build();

        Assert.Equal(Custom, client.ResolveChocoExecutable());
    }

    [Fact]
    public void UntrustedCustomPathIsRefused()
    {
        var (client, files) = Build();
        files.Trusted = false;

        Assert.Null(client.ResolveChocoExecutable());
    }

    [Fact]
    public void MissingCustomFileFallsBackToDefault()
    {
        var (client, files) = Build();
        files.ExistingFiles.Remove(Custom);

        Assert.Equal(files.ChocoExecutable, client.ResolveChocoExecutable());
    }
}
