using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Core.Elevation;
using WinProvision.Core.Process;
using WinProvision.Providers.MicrosoftStore.Bootstrap;
using WinProvision.Providers.MicrosoftStore.Catalog;
using WinProvision.Providers.MicrosoftStore.Installer;
using WinProvision.Providers.MicrosoftStore.Interop;
using WinProvision.Providers.MicrosoftStore.Inventory;
using WinProvision.Providers.MicrosoftStore.Orchestrator;
using Xunit;

namespace WinProvision.Providers.Tests;

/// <summary>Records each removal and answers with the test's chosen outcome. Stands in for the WinRT remover.</summary>
internal sealed class FakeAppxRemover(Func<string, OperationResult> handler) : IAppxPackageRemover
{
    public List<string> Calls { get; } = [];

    public Task<OperationResult> RemoveAsync(string packageFullName, CancellationToken cancellationToken = default)
    {
        Calls.Add(packageFullName);
        return Task.FromResult(handler(packageFullName));
    }
}

public sealed class MicrosoftStoreInstallerTests
{
    private const string SpotifyFullName = "SpotifyAB.SpotifyMusic_1.312.2781.0_x64__zpdnekdrzrea0";
    private const string SpotifyFamily = "SpotifyAB.SpotifyMusic_zpdnekdrzrea0";
    private const string SpotifyProductId = "9NCBCSZSJRSB";
    private const string VsCodeProductId = "XP9KHM4BK9FZ7Q";
    private const string StoreSelfProductId = "9WZDNCRFJBMP";
    private const int ExitCodeStatusControlC = unchecked((int)0xC000013A);

    private static (StoreInstaller Installer, FakeProcessRunner Runner, FakeAppxRemover Remover) Build(
        int exitCode = 0,
        string stdout = "",
        string stderr = "",
        OperationResult? removeResult = null)
    {
        var files = new FakeStoreFiles();
        files.ExistingFiles.Add(files.StoreAlias);
        var runner = new FakeProcessRunner(_ => new ProcessRunResult(exitCode, stdout, stderr, false));
        var remover = new FakeAppxRemover(_ => removeResult ?? OperationResult.Ok("removido"));
        var installer = new StoreInstaller(new StoreClient(runner, files), remover);
        return (installer, runner, remover);
    }

    [Fact]
    public async Task InstallRunsStoreInstallWithTheProductId()
    {
        var (installer, runner, _) = Build();

        var result = await installer.InstallAsync(VsCodeProductId);

        Assert.True(result.IsSuccess);
        Assert.Equal(["install", VsCodeProductId], runner.Calls.Single().Arguments);
    }

    [Fact]
    public async Task InstallRejectsArgumentsThatLookLikeFlags()
    {
        var (installer, runner, _) = Build();

        var result = await installer.InstallAsync("--help");

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task PurchaseRequiredIsReportedEvenWhenStoreExitsWithZero()
    {
        var (installer, _, _) = Build(stdout: "Error: You don’t own this product. You can purchase it from the Microsoft Store app.");

        var result = await installer.InstallAsync(VsCodeProductId);

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.PurchaseRequired, result.ErrorCode);
        Assert.Contains(VsCodeProductId, result.Message);
    }

    [Fact]
    public async Task InstallFailsOnNonZeroExitWithoutAnErrorLine()
    {
        var (installer, _, _) = Build(exitCode: 1);

        var result = await installer.InstallAsync(VsCodeProductId);

        Assert.Equal(OperationErrorCode.ProcessNonZeroExit, result.ErrorCode);
        Assert.Equal(1, result.NativeExitCode);
    }

    [Fact]
    public async Task UpdateRunsStoreUpdateWithApply()
    {
        var (installer, runner, _) = Build();

        var result = await installer.UpdateAsync(VsCodeProductId);

        Assert.True(result.IsSuccess);
        Assert.Equal(["update", VsCodeProductId, "--apply"], runner.Calls.Single().Arguments);
    }

    [Fact]
    public async Task SelfUpdateTerminationOfTheStoreIsSuccess()
    {
        var (installer, _, _) = Build(exitCode: ExitCodeStatusControlC, stdout: "Downloading: Microsoft Store");

        var result = await installer.UpdateAsync(StoreSelfProductId);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Win32ErrorOneZeroZeroSevenDuringStoreSelfUpdateIsSuccess()
    {
        var (installer, _, _) = Build(exitCode: StoreOperationOutput.ErrorProcessAborted);

        var result = await installer.UpdateAsync(StoreIdentity.StorePackageFamilyName);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task TheSameTerminationCodeIsAFailureForAnotherApp()
    {
        var (installer, _, _) = Build(exitCode: ExitCodeStatusControlC);

        var result = await installer.UpdateAsync(VsCodeProductId);

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.ProcessNonZeroExit, result.ErrorCode);
    }

    [Fact]
    public async Task SelfUpdateTerminationWithAnErrorLineIsStillAFailure()
    {
        var (installer, _, _) = Build(exitCode: StoreOperationOutput.ErrorProcessAborted, stdout: "Error: Update failed.");

        var result = await installer.UpdateAsync(StoreSelfProductId);

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task ErrorLineIsAFailureEvenWithExitCodeZeroOnUpdate()
    {
        var (installer, _, _) = Build(stdout: "Error: Access is denied.");

        var result = await installer.UpdateAsync(VsCodeProductId);

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task UninstallRemovesTheMsixFullNameThroughTheRemover()
    {
        var (installer, runner, remover) = Build();

        var result = await installer.UninstallAsync(SpotifyFullName);

        Assert.True(result.IsSuccess);
        Assert.Equal([SpotifyFullName], remover.Calls);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task UninstallRejectsFullNamesWithUnsafeCharacters()
    {
        var (installer, _, remover) = Build();

        var result = await installer.UninstallAsync("bad name;rm -rf");

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
        Assert.Empty(remover.Calls);
    }

    [Fact]
    public async Task UninstallPropagatesARemoverFailure()
    {
        var (installer, _, _) = Build(removeResult: OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit, "negado"));

        var result = await installer.UninstallAsync(SpotifyFullName);

        Assert.False(result.IsSuccess);
        Assert.Equal("negado", result.Message);
    }

    [Theory]
    [InlineData(ExitCodeStatusControlC, true)]
    [InlineData(unchecked((int)0x40010004), true)]
    [InlineData(1067, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public void OnlyTheThreeSelfUpdateTerminationCodesCountAsTermination(int code, bool expected) =>
        Assert.Equal(expected, StoreOperationOutput.IsSelfUpdateTerminationCode(code));
}

public sealed class MicrosoftStoreOrchestratorTests
{
    private const string SpotifyFullName = "SpotifyAB.SpotifyMusic_1.312.2781.0_x64__zpdnekdrzrea0";
    private const string SpotifyFamily = "SpotifyAB.SpotifyMusic_zpdnekdrzrea0";
    private const string SpotifyProductId = "9NCBCSZSJRSB";
    private const string VsCodeProductId = "XP9KHM4BK9FZ7Q";

    private sealed record Harness(
        StoreOrchestrator Orchestrator,
        FakeProcessRunner Runner,
        FakeAppxRemover Remover,
        StoreIdentityMap Identities);

    private static Harness Build(
        PrivilegeLevel privilege = PrivilegeLevel.StandardUser,
        bool storePresent = true,
        IReadOnlyList<InstalledAppxPackage>? appxPackages = null)
    {
        var files = new FakeStoreFiles();
        if (storePresent)
            files.ExistingFiles.Add(files.StoreAlias);

        var runner = new FakeProcessRunner(_ => new ProcessRunResult(0, string.Empty, string.Empty, false));
        var client = new StoreClient(runner, files);
        var environment = new FakeExecutionEnvironment(privilege);
        var identities = new StoreIdentityMap();
        var appx = new InstalledAppxIndex(new FixedAppxSource(appxPackages ?? []));
        var remover = new FakeAppxRemover(_ => OperationResult.Ok("removido"));

        var orchestrator = new StoreOrchestrator(
            client,
            new StoreBootstrap(client, files, environment, TimeSpan.Zero, 1),
            new StoreCatalog(client, identities),
            new StoreInventory(client, identities, appx),
            new StoreInstaller(client, remover),
            identities,
            appx,
            environment);

        return new Harness(orchestrator, runner, remover, identities);
    }

    private static PackageIdentity Store(string id) => new(StoreIdentity.ProviderId, id);

    [Fact]
    public async Task StoreOutputIsForwardedWithoutAnsiColorCodes()
    {
        var files = new FakeStoreFiles();
        files.ExistingFiles.Add(files.StoreAlias);
        var runner = new FakeProcessRunner(options =>
        {
            options.OnStandardOutput?.Invoke("\u001b[38;5;12mDownloading\u001b[0m: 46%");
            return new ProcessRunResult(0, string.Empty, string.Empty, false);
        });
        var installer = new StoreInstaller(new StoreClient(runner, files), new FakeAppxRemover(_ => OperationResult.Ok("ok")));
        var messages = new List<string>();

        await installer.UpdateAsync("Microsoft.ScreenSketch_8wekyb3d8bbwe", new Progress<OperationProgress>(p => messages.Add(p.Message ?? string.Empty)));
        await Task.Delay(100);

        Assert.Contains("Downloading: 46%", messages);
        Assert.DoesNotContain(messages, m => m.Contains('\u001b'));
    }

    [Fact]
    public async Task UpgradeOfAnMsixProductUsesItsPackageFamilyAsTheUpdateTarget()
    {
        var harness = Build();
        harness.Identities.RememberFamily("Microsoft.PowerAutomateDesktop_8wekyb3d8bbwe", "9NFTCH6J7FHV");

        await harness.Orchestrator.UpgradeAsync(new InstallRequest(Store("9NFTCH6J7FHV")));

        var call = Assert.Single(harness.Runner.Calls);
        Assert.Equal(["update", "Microsoft.PowerAutomateDesktop_8wekyb3d8bbwe", "--apply"], call.Arguments);
    }

    [Fact]
    public async Task SystemDefersStoreInstallToAUserSession()
    {
        var harness = Build(PrivilegeLevel.System);

        var result = await harness.Orchestrator.InstallAsync(new InstallRequest(Store(VsCodeProductId)));

        Assert.Equal(OperationErrorCode.SessionNotInteractive, result.ErrorCode);
        Assert.Empty(harness.Runner.Calls);
    }

    [Fact]
    public async Task InstallWithoutStoreCliIsProviderUnavailable()
    {
        var harness = Build(storePresent: false);

        var result = await harness.Orchestrator.InstallAsync(new InstallRequest(Store(VsCodeProductId)));

        Assert.Equal(OperationErrorCode.ProviderUnavailable, result.ErrorCode);
        Assert.Empty(harness.Runner.Calls);
    }

    [Fact]
    public async Task InstallRefusesAVersionPinAndMachineScope()
    {
        var harness = Build();

        var pinned = await harness.Orchestrator.InstallAsync(new InstallRequest(Store(VsCodeProductId), Version: "1.0"));
        var machine = await harness.Orchestrator.InstallAsync(new InstallRequest(Store(VsCodeProductId), Scope: PackageScope.Machine));

        Assert.Equal(OperationErrorCode.InvalidArgument, pinned.ErrorCode);
        Assert.Equal(OperationErrorCode.InvalidArgument, machine.ErrorCode);
        Assert.Empty(harness.Runner.Calls);
    }

    [Fact]
    public async Task InstallRunsStoreInstallForAProductThatIsNotInstalled()
    {
        var harness = Build();

        var result = await harness.Orchestrator.InstallAsync(new InstallRequest(Store(VsCodeProductId)));

        Assert.True(result.IsSuccess);
        Assert.Contains(harness.Runner.Calls, call => call.Arguments.SequenceEqual(["install", VsCodeProductId]));
    }

    [Fact]
    public async Task UninstallResolvesTheFamilyAndRemovesTheAppxPackage()
    {
        var package = new InstalledAppxPackage(SpotifyFullName, "Spotify", "C:\\fake\\Spotify");
        var harness = Build(appxPackages: [package]);
        harness.Identities.RememberFamily(SpotifyFamily, SpotifyProductId);

        var result = await harness.Orchestrator.UninstallAsync(new UninstallRequest(Store(SpotifyProductId)));

        Assert.True(result.IsSuccess);
        Assert.Equal([SpotifyFullName], harness.Remover.Calls);
        Assert.Empty(harness.Runner.Calls);
    }

    [Fact]
    public async Task UninstallAcceptsAFamilyNameWithoutTheIdentityMap()
    {
        var package = new InstalledAppxPackage(SpotifyFullName, "Spotify", "C:\\fake\\Spotify");
        var harness = Build(appxPackages: [package]);

        var result = await harness.Orchestrator.UninstallAsync(new UninstallRequest(Store(SpotifyFamily)));

        Assert.True(result.IsSuccess);
        Assert.Equal([SpotifyFullName], harness.Remover.Calls);
    }

    [Fact]
    public async Task UninstallOfAWin32StoreAppIsRefusedWithPackageNotFound()
    {
        var harness = Build();

        var result = await harness.Orchestrator.UninstallAsync(new UninstallRequest(Store(VsCodeProductId)));

        Assert.Equal(OperationErrorCode.PackageNotFound, result.ErrorCode);
        Assert.Empty(harness.Remover.Calls);
    }

    [Fact]
    public async Task UninstallUnderSystemIsDeferredToAUserSession()
    {
        var package = new InstalledAppxPackage(SpotifyFullName, "Spotify", "C:\\fake\\Spotify");
        var harness = Build(PrivilegeLevel.System, appxPackages: [package]);
        harness.Identities.RememberFamily(SpotifyFamily, SpotifyProductId);

        var result = await harness.Orchestrator.UninstallAsync(new UninstallRequest(Store(SpotifyProductId)));

        Assert.Equal(OperationErrorCode.SessionNotInteractive, result.ErrorCode);
        Assert.Empty(harness.Remover.Calls);
    }

    [Fact]
    public async Task ForeignProviderIdsAreRefused()
    {
        var harness = Build();

        var result = await harness.Orchestrator.InstallAsync(new InstallRequest(new PackageIdentity("winget", VsCodeProductId)));

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
        Assert.Empty(harness.Runner.Calls);
    }
}
