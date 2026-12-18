using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Core.Process;
using WinProvision.Providers.MicrosoftStore.Bootstrap;
using WinProvision.Providers.MicrosoftStore.Catalog;
using WinProvision.Providers.MicrosoftStore.Interop;
using WinProvision.Providers.MicrosoftStore.Inventory;
using Xunit;

namespace WinProvision.Providers.Tests;

/// <summary>
/// Saídas reais do <c>store.exe</c> (v22610.1401.18.0, capturadas em 2026-12-07 no Windows 11), copiadas das fixtures
/// do UniGetUI (MIT). Os blocos marcados como "recortado" foram reduzidos e os demais estão íntegros.
/// </summary>
internal static class StoreFixtures
{
    public const string Installed = """
        Loading installed applications…

        ── Installed apps (9 found) ────────────────────────────────────────────────────

        ┌──────────────────────┬──────────────────────┬───────────────────┬────────────┐
        │ Name                 │ Publisher            │ Version           │ Date       │
        ├──────────────────────┼──────────────────────┼───────────────────┼────────────┤
        │ AVC Encoder Video    │ Microsoft            │ 1.1.57.0          │ 2026-11-28 │
        │ Extension            │ Corporation          │                   │            │
        │ CrystalDiskInfo      │ Crystal Dew World    │ 9.9.5             │ 2026-12-07 │
        │ Discord              │ Discord, Inc.        │ 1.0.9271          │ 2026-12-07 │
        │ HEVC Video           │ Microsoft            │ 2.5.55.0          │ 2026-12-03 │
        │ Extensions from      │ Corporation          │                   │            │
        │ Device Manufacturer  │                      │                   │            │
        │ OBS Studio           │ OBS Project          │ 33.0.1            │ 2026-12-07 │
        │ PowerShell           │ Microsoft            │ 7.7.0.0           │ 2026-11-28 │
        │                      │ Corporation          │                   │            │
        │ Spotify - Music and  │ Spotify AB           │ 1.312.2781.0      │ 2026-12-03 │
        │ Podcasts             │                      │                   │            │
        │ Windows Calculator   │ Microsoft            │ 11.2607.0.0       │ 2026-11-28 │
        │                      │ Corporation          │                   │            │
        │ Windows Terminal     │ Microsoft            │ 1.25.3131.0       │ 2026-11-28 │
        │                      │ Corporation          │                   │            │
        └──────────────────────┴──────────────────────┴───────────────────┴────────────┘
        """;

    public const string SearchVsCode = """
        Searching for "Visual Studio Code"…

        ── Search Results for "Visual Studio Code" ─────────────────────────────────────

        ┌─────────────────┬────────────────┬─────────────────┬─────────────────┬───────┐
        │ Name            │ Product ID     │ Publisher       │ Categories      │ Price │
        ├─────────────────┼────────────────┼─────────────────┼─────────────────┼───────┤
        │ Visual Studio   │ XP8LFCZM790F6B │ Microsoft       │ Developer tools │ Free  │
        │ Code - Insiders │                │ Corporation     │                 │       │
        │ Visual Studio   │ XP9KHM4BK9FZ7Q │ Microsoft       │ Developer tools │ Free  │
        │ Code            │                │ Corporation     │                 │       │
        │ Visual Studio   │ XPDCFJDKLZJLP8 │ Microsoft       │ Developer tools │ Free  │
        │ Community       │                │ Corporation     │                 │       │
        │ Docker Desktop  │ XP8CBJ40XLBWKX │ Docker, Inc     │ Developer tools │ Free  │
        │ Windows         │ 9N0DX20HK701   │ Microsoft       │ Developer tools │ Free  │
        │ Terminal        │                │ Corporation     │                 │       │
        │ Windows         │ 9N8G5RFZ9XK3   │ Microsoft       │ Developer tools │ Free  │
        │ Terminal        │                │ Corporation     │                 │       │
        │ Preview         │                │                 │                 │       │
        │ Visual Studio / │ 9MVLFK6TR4D4   │ UsefulApp       │ Developer tools │ Free  │
        │ Code for        │                │                 │                 │       │
        │ Command Palette │                │                 │                 │       │
        │ Microsoft Edge  │ 9MZBFRMZ0MNJ   │ Microsoft       │ Developer tools │ Free  │
        │ DevTools        │                │ Corporation     │                 │       │
        │ Preview         │                │                 │                 │       │
        │ ILSpy Fresh     │ XP8C26VDWLP4T4 │ ICSharpCode     │ Developer tools │ Free  │
        │                 │                │ Team            │                 │       │
        │ Code::Blocks    │ XPDM24HMT29WSS │ Martin Halle    │ Developer tools │ Free  │
        │ Microsoft       │ XP89DCGQ3K6VLD │ Microsoft       │ Developer tools │ Free  │
        │ PowerToys       │                │ Corporation     │                 │       │
        │ Microsoft Store │ 9P53PC5S0PHJ   │ Microsoft       │ Developer tools │ Free  │
        │ Developer CLI   │                │ Corporation     │                 │       │
        │ JavaScript      │ 9NBLGGH16MGK   │ Melvin Dev      │ Developer tools │ Free  │
        │ Studio          │                │                 │                 │       │
        │ DBeaver CE      │ 9PNKDR50694P   │ DBeaver Corp    │ Developer tools │ Free  │
        │ JetBrains       │ XPFPPN5PLH3BFV │ JetBrains       │ Productivity    │ Free  │
        │ Toolbox         │                │ s.r.o.          │                 │       │
        │ Microsoft       │ 9N0TN65P5BF6   │ Microsoft       │ Developer tools │ Free  │
        │ Emulator        │                │ Corporation     │                 │       │
        │ Win App         │ 9N4HKQ11V72W   │ Apppre Mobile   │ Utilities &     │ Free  │
        │ Launcher -      │                │                 │ tools           │       │
        │ Mail, File,     │                │                 │                 │       │
        │ cleaner         │                │                 │                 │       │
        │ PowerShell      │ 9P95ZZKTNRN4   │ Microsoft       │ Developer tools │ Free  │
        │ Preview         │                │ Corporation     │                 │       │
        │ He3             │ XPFFF89KR9C9VW │ Shenzhen Hesan  │ Developer tools │ Free  │
        │                 │                │ Technology Co., │                 │       │
        │                 │                │ Ltd.            │                 │       │
        │ Fluent Terminal │ 9P2KRLMFXF9T   │ FS Apps         │ Developer tools │ Free  │
        └─────────────────┴────────────────┴─────────────────┴─────────────────┴───────┘
        """;

    public const string ShowVsCode = """
        Getting product XP9KHM4BK9FZ7Q…

        Basic Information
        ────────────────────
          Name            : Visual Studio Code
          Publisher       : Microsoft Corporation
          Developer       : Microsoft
          Categories      : Developer tools
          Price           : Free
          Age Rating      : Pegi 3

        Description
        ───────────────
          Visual Studio Code is a free, lightweight, and extensible code editor for
          building web, desktop, and mobile applications, using any programming
          language and framework.

        Technical Information
        ─────────────────────────
          Product ID      : XP9KHM4BK9FZ7Q
          Publisher ID    : 10100100
        """;

    /// <summary>Recortado: só as seções que o provedor lê, com o PFN da Spotify (que a saída real informa).</summary>
    public const string ShowSpotify = """
        Basic Information
        ────────────────────
          Name            : Spotify - Music and Podcasts
          Publisher       : Spotify AB
          Categories      : Music
          Price           : Free (with free trial)

        Description
        ───────────────
          Love music and podcasts? Play your favorite songs, podcasts and albums on
          Windows with Spotify.

        Technical Information
        ─────────────────────────
          Product ID      : 9NCBCSZSJRSB
          PFN             : SpotifyAB.SpotifyMusic_zpdnekdrzrea0
        """;

    public const string ShowNoMatch = """
        Looking up product…

        No matches found for 'zzqxwvnonexistentproduct'

        No product found.
        """;

    public const string UpdatesNone = """
        Checking for updates…

        No updates found.
        """;

    /// <summary>
    /// INFERIDO, não capturado: a saída real de "store updates" com linhas não foi observada. Serve para exercitar o parser
    /// das colunas de atualização. Validar contra <c>store updates</c> real antes de confiar no formato.
    /// </summary>
    public const string UpdatesInferredTable = """
        Checking for updates…

        ┌──────────────┬──────────────┬─────────────┬─────────────┐
        │ Name         │ Product ID   │ Installed   │ Available   │
        ├──────────────┼──────────────┼─────────────┼─────────────┤
        │ CrystalDisk  │ 9NBLGGH4SXYZ │ 9.9.5       │ 9.10.0      │
        │ Info         │              │             │             │
        │ Discord      │ 9NBLGGH1XYZ2 │ 1.0.9271    │ 1.0.9300    │
        └──────────────┴──────────────┴─────────────┴─────────────┘
        """;
}

/// <summary>Fake of the Store file facts, with <c>store.exe</c> presence controlled by the test.</summary>
internal sealed class FakeStoreFiles : IStoreFileProbe
{
    public string WindowsAppsDirectory { get; } = Path.Combine("C:", "fake", "WindowsApps");

    public string SystemDirectory { get; } = Path.Combine("C:", "fake", "System32");

    public HashSet<string> ExistingFiles { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string StoreAlias => Path.Combine(WindowsAppsDirectory, StoreClient.StoreExecutableName);

    public bool FileExists(string path) => ExistingFiles.Contains(path);
}

public sealed class MicrosoftStoreBootstrapTests
{
    private static readonly string OkEmpty = string.Empty;

    private static (StoreBootstrap Bootstrap, FakeProcessRunner Runner, FakeStoreFiles Files) Build(
        PrivilegeLevel privilege,
        bool storePresent,
        Func<ProcessRunOptions, ProcessRunResult>? handler = null,
        int maxAttempts = 3)
    {
        var files = new FakeStoreFiles();
        if (storePresent)
            files.ExistingFiles.Add(files.StoreAlias);

        var runner = new FakeProcessRunner(handler ?? (_ => new ProcessRunResult(0, OkEmpty, OkEmpty, false)));
        var client = new StoreClient(runner, files);
        var bootstrap = new StoreBootstrap(client, files, new FakeExecutionEnvironment(privilege), TimeSpan.Zero, maxAttempts);
        return (bootstrap, runner, files);
    }

    [Fact]
    public async Task UserWithStoreIsAvailableWithoutRunningAnything()
    {
        var (bootstrap, runner, _) = Build(PrivilegeLevel.StandardUser, storePresent: true);

        var probe = await bootstrap.ProbeAsync();
        var ready = await bootstrap.EnsureReadyAsync();

        Assert.Equal(StoreHealth.Available, probe.Value!.Health);
        Assert.True(probe.Value.IsUsable);
        Assert.True(ready.IsSuccess);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task SystemDefersStoreOperationsToAUserSession()
    {
        var (bootstrap, runner, _) = Build(PrivilegeLevel.System, storePresent: true);

        var probe = await bootstrap.ProbeAsync();
        var ready = await bootstrap.EnsureReadyAsync();

        Assert.Equal(StoreHealth.RunningAsSystem, probe.Value!.Health);
        Assert.False(ready.IsSuccess);
        Assert.Equal(OperationErrorCode.SessionNotInteractive, ready.ErrorCode);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task MissingStoreIsRestoredWithWsResetThenVerified()
    {
        // wsreset creates store.exe, so the probe that follows must see it.
        FakeStoreFiles? filesRef = null;
        var (bootstrap, runner, files) = Build(PrivilegeLevel.StandardUser, storePresent: false, handler: options =>
        {
            if (options.FileName.EndsWith(StoreClient.WsResetExecutableName, StringComparison.OrdinalIgnoreCase))
                filesRef!.ExistingFiles.Add(filesRef.StoreAlias);
            return new ProcessRunResult(0, OkEmpty, OkEmpty, false);
        });
        filesRef = files;

        var ready = await bootstrap.EnsureReadyAsync();

        Assert.True(ready.IsSuccess);
        var call = Assert.Single(runner.Calls);
        Assert.EndsWith(StoreClient.WsResetExecutableName, call.FileName, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["-i"], call.Arguments.ToArray());
    }

    [Fact]
    public async Task StoreStillMissingAfterWsResetFailsAsProviderUnavailable()
    {
        var (bootstrap, runner, _) = Build(PrivilegeLevel.StandardUser, storePresent: false, maxAttempts: 3);

        var ready = await bootstrap.EnsureReadyAsync();

        Assert.False(ready.IsSuccess);
        Assert.Equal(OperationErrorCode.ProviderUnavailable, ready.ErrorCode);
        Assert.Single(runner.Calls);
    }

    [Fact]
    public async Task CheckHealthReportsUsabilityOfTheCurrentContext()
    {
        var (available, _, _) = Build(PrivilegeLevel.StandardUser, storePresent: true);
        var (system, _, _) = Build(PrivilegeLevel.System, storePresent: true);

        Assert.True((await available.CheckHealthAsync()).Value);
        Assert.False((await system.CheckHealthAsync()).Value);
    }
}

public sealed class MicrosoftStoreCatalogTests
{
    private static (StoreCatalog Catalog, FakeProcessRunner Runner, StoreIdentityMap Identities) Build(string output, int exitCode = 0)
    {
        var files = new FakeStoreFiles();
        files.ExistingFiles.Add(files.StoreAlias);
        var runner = new FakeProcessRunner(_ => new ProcessRunResult(exitCode, output, string.Empty, false));
        var identities = new StoreIdentityMap();
        return (new StoreCatalog(new StoreClient(runner, files), identities), runner, identities);
    }

    [Fact]
    public async Task SearchParsesWrappedRowsAndDeduplicatesByProductId()
    {
        var (catalog, runner, _) = Build(StoreFixtures.SearchVsCode);

        var result = await catalog.SearchAsync("Visual Studio Code", 100);

        Assert.True(result.IsSuccess);
        Assert.Equal(20, result.Value!.Count);
        Assert.Equal("Visual Studio Code - Insiders", result.Value[0].Name);
        Assert.Equal("XP8LFCZM790F6B", result.Value[0].Identity.PackageId);
        Assert.Equal("msstore", result.Value[0].Identity.ProviderId);
        Assert.Equal("Microsoft Corporation", result.Value[0].Publisher);
        Assert.Equal("Visual Studio / Code for Command Palette", result.Value[6].Name);
        Assert.Equal(["search", "Visual Studio Code"], runner.Calls[0].Arguments.ToArray());
    }

    [Fact]
    public async Task SearchRespectsTheLimit()
    {
        var (catalog, _, _) = Build(StoreFixtures.SearchVsCode);

        var result = await catalog.SearchAsync("code", 3);

        Assert.Equal(3, result.Value!.Count);
    }

    [Fact]
    public async Task SearchRejectsArgumentsThatLookLikeFlags()
    {
        var (catalog, runner, _) = Build(StoreFixtures.SearchVsCode);

        var result = await catalog.SearchAsync("--help");

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task SearchTreatsAnErrorLineAsFailureEvenWithExitCodeZero()
    {
        var (catalog, _, _) = Build("Searching…\n\nError: Store service unavailable.\n");

        var result = await catalog.SearchAsync("git");

        Assert.Equal(OperationErrorCode.CatalogError, result.ErrorCode);
        Assert.Contains("Store service unavailable", result.Message);
    }

    [Fact]
    public async Task ShowParsesBasicAndTechnicalSections()
    {
        var (catalog, _, _) = Build(StoreFixtures.ShowVsCode);

        var result = await catalog.ShowAsync("XP9KHM4BK9FZ7Q");

        Assert.True(result.IsSuccess);
        Assert.Equal("Visual Studio Code", result.Value!.Name);
        Assert.Equal("Microsoft Corporation", result.Value.Publisher);
        Assert.Equal("XP9KHM4BK9FZ7Q", result.Value.Identity.PackageId);
        Assert.StartsWith("Visual Studio Code is a free", result.Value.Description);
        Assert.Equal("https://apps.microsoft.com/detail/XP9KHM4BK9FZ7Q", result.Value.Homepage);
        Assert.Equal(result.Value.Homepage, result.Value.ManifestUrl);
        Assert.StartsWith("Microsoft Store", result.Value.InstallerType);
    }

    [Fact]
    public async Task ShowLearnsTheProductFamilyIntoTheIdentityMap()
    {
        var (catalog, _, identities) = Build(StoreFixtures.ShowSpotify);

        var result = await catalog.ShowAsync("9NCBCSZSJRSB");

        Assert.True(result.IsSuccess);
        Assert.Equal("SpotifyAB.SpotifyMusic_zpdnekdrzrea0", identities.FamilyForProductId("9NCBCSZSJRSB"));
        Assert.Equal("9NCBCSZSJRSB", identities.ProductIdForFamily("SpotifyAB.SpotifyMusic_zpdnekdrzrea0"));
    }

    [Fact]
    public async Task ShowReportsAMissingProductAsPackageNotFound()
    {
        var (catalog, _, _) = Build(StoreFixtures.ShowNoMatch);

        var result = await catalog.ShowAsync("zzqxwvnonexistentproduct");

        Assert.Equal(OperationErrorCode.PackageNotFound, result.ErrorCode);
    }
}

public sealed class MicrosoftStoreInventoryTests
{
    private static (StoreInventory Inventory, StoreIdentityMap Identities) Build(
        string output,
        IReadOnlyList<InstalledAppxPackage>? appxPackages = null)
    {
        var files = new FakeStoreFiles();
        files.ExistingFiles.Add(files.StoreAlias);
        var runner = new FakeProcessRunner(_ => new ProcessRunResult(0, output, string.Empty, false));
        var identities = new StoreIdentityMap();
        var appx = new InstalledAppxIndex(new FixedAppxSource(appxPackages ?? []));
        return (new StoreInventory(new StoreClient(runner, files), identities, appx), identities);
    }

    [Fact]
    public async Task InstalledParsesEveryAppWithWrappedNames()
    {
        var (inventory, _) = Build(StoreFixtures.Installed);

        var result = await inventory.ListInstalledAsync();

        Assert.True(result.IsSuccess);
        var names = result.Value!.Select(p => p.Name).ToArray();
        Assert.Equal(9, names.Length);
        Assert.Equal("AVC Encoder Video Extension", names[0]);
        Assert.Equal("HEVC Video Extensions from Device Manufacturer", names[3]);
        Assert.Equal("Spotify - Music and Podcasts", names[6]);
        Assert.Equal("1.312.2781.0", result.Value!.Single(p => p.Name.StartsWith("Spotify", StringComparison.Ordinal)).InstalledVersion);
        Assert.All(result.Value!, p => Assert.Equal(PackageScope.User, p.Scope));
    }

    [Fact]
    public async Task InstalledFallsBackToTheNameWhenNoProductIdIsKnown()
    {
        var (inventory, _) = Build(StoreFixtures.Installed);

        var result = await inventory.ListInstalledAsync();

        Assert.Equal("Discord", result.Value!.Single(p => p.Name == "Discord").Identity.PackageId);
    }

    [Fact]
    public async Task InstalledRecoversTheProductIdThroughTheAppxIndexAndIdentityMap()
    {
        var calculator = new InstalledAppxPackage(
            "Microsoft.WindowsCalculator_11.2607.0.0_x64__8wekyb3d8bbwe",
            "Windows Calculator",
            Path.Combine("C:", "fake", "Calc"));
        var (inventory, identities) = Build(StoreFixtures.Installed, [calculator]);
        identities.RememberFamily("Microsoft.WindowsCalculator_8wekyb3d8bbwe", "9WZDNCRFHVN5");

        var result = await inventory.ListInstalledAsync();

        Assert.Equal("9WZDNCRFHVN5", result.Value!.Single(p => p.Name == "Windows Calculator").Identity.PackageId);
    }

    [Fact]
    public async Task InstalledUsesTheFamilyNameWhenTheProductIsUnknown()
    {
        var calculator = new InstalledAppxPackage(
            "Microsoft.WindowsCalculator_11.2607.0.0_x64__8wekyb3d8bbwe",
            "Windows Calculator",
            Path.Combine("C:", "fake", "Calc"));
        var (inventory, _) = Build(StoreFixtures.Installed, [calculator]);

        var result = await inventory.ListInstalledAsync();

        Assert.Equal("Microsoft.WindowsCalculator_8wekyb3d8bbwe", result.Value!.Single(p => p.Name == "Windows Calculator").Identity.PackageId);
    }

    [Fact]
    public async Task NoUpdatesIsAnEmptySuccessfulResult()
    {
        var (inventory, _) = Build(StoreFixtures.UpdatesNone);

        var result = await inventory.ListUpgradesAsync();

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task UpdatesReadCurrentAndAvailableVersions()
    {
        // Inferred layout, see StoreFixtures.UpdatesInferredTable.
        var (inventory, _) = Build(StoreFixtures.UpdatesInferredTable);

        var result = await inventory.ListUpgradesAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Count);
        var discord = result.Value.Single(p => p.Name == "Discord");
        Assert.Equal("9NBLGGH1XYZ2", discord.Identity.PackageId);
        Assert.Equal("1.0.9271", discord.InstalledVersion);
        Assert.Equal("1.0.9300", discord.AvailableVersion);
        Assert.Equal("CrystalDisk Info", result.Value.Single(p => p.Name.StartsWith("CrystalDisk", StringComparison.Ordinal)).Name);
    }
}

/// <summary>Serves a fixed list of AppX packages, so the index never reads the real registry in tests.</summary>
internal sealed class FixedAppxSource(IReadOnlyList<InstalledAppxPackage> packages) : IAppxPackageSource
{
    public IReadOnlyList<InstalledAppxPackage> ReadPackages() => packages;
}
