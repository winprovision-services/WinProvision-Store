using System.Net;
using System.Text;
using WinProvision.Contracts.Download;
using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Notifications;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Contracts.Scheduling;
using WinProvision.Contracts.Settings;
using WinProvision.Contracts.Updates;
using WinProvision.Orchestration;
using WinProvision.Platform.AutoUpdate;
using WinProvision.Platform.Scheduler;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class PackageAutoUpdaterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wp-autoupdate-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task SkipsIgnoredPackagesByIdAndByProviderQualifiedId()
    {
        var provider = new FakeProvider(ProviderIds.WinGet,
            Upgrade("Git.Git", "Git"), Upgrade("Mozilla.Firefox", "Firefox"), Upgrade("Notepad.Notepad", "Notepad"))
        {
            UpgradeFailures = new HashSet<string>(),
        };
        var settings = new FakeSettings(new AppSettings
        {
            AutoUpdate = new AutoUpdateSettings { Enabled = true },
            Packages = new PackageSettings { IgnoredPackages = ["git.git", "winget:Mozilla.Firefox"] },
        });
        var updater = BuildUpdater(provider, settings, new FakeNotifications());

        var result = await updater.RunAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(["Notepad.Notepad"], provider.UpgradedIds);
        Assert.Equal(PackageUpdateStatus.Skipped, result.Value!.Single(o => o.Identity.PackageId == "Git.Git").Status);
        Assert.Equal(PackageUpdateStatus.Skipped, result.Value!.Single(o => o.Identity.PackageId == "Mozilla.Firefox").Status);
    }

    [Fact]
    public async Task SkipsPackagesIgnoredOnTheUpdatesPage()
    {
        var provider = new FakeProvider(ProviderIds.WinGet, Upgrade("A.One", "One"), Upgrade("B.Two", "Two"));
        var updater = BuildUpdater(provider, Enabled(), new FakeNotifications(),
            isIgnoredByUser: item => item.Identity.PackageId == "A.One");

        var result = await updater.RunAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(["B.Two"], provider.UpgradedIds);
    }

    [Fact]
    public async Task SkipsUpdatesYoungerThanTheMinimumAge()
    {
        var now = new DateTimeOffset(2026, 6, 30, 12, 0, 0, TimeSpan.Zero);
        var provider = new FakeProvider(ProviderIds.WinGet,
            Upgrade("Novo.Pacote", "Novo"), Upgrade("Velho.Pacote", "Velho"), Upgrade("Sem.Data", "SemData"));
        provider.ReleaseDates["Novo.Pacote"] = now.AddDays(-2).ToString("O");
        provider.ReleaseDates["Velho.Pacote"] = now.AddDays(-20).ToString("O");
        var settings = new FakeSettings(new AppSettings
        {
            AutoUpdate = new AutoUpdateSettings { Enabled = true },
            Packages = new PackageSettings { MinimumUpdateAge = "7" },
        });
        var updater = BuildUpdater(provider, settings, new FakeNotifications(), clock: new FixedClock(now));

        var result = await updater.RunAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(["Velho.Pacote", "Sem.Data"], provider.UpgradedIds);
        var skipped = result.Value!.Single(o => o.Identity.PackageId == "Novo.Pacote");
        Assert.Equal(PackageUpdateStatus.Skipped, skipped.Status);
        Assert.Contains("7", skipped.Message);
    }

    [Fact]
    public async Task SkipsPackagesWhoseInstallerHostChanged()
    {
        var provider = new FakeProvider(ProviderIds.WinGet, Upgrade("Suspeito.App", "Suspeito"), Upgrade("Normal.App", "Normal"));
        provider.HostChanged.Add("Suspeito.App");
        var updater = BuildUpdater(provider, Enabled(), new FakeNotifications());

        var result = await updater.RunAsync();

        Assert.Equal(["Normal.App"], provider.UpgradedIds);
        var skipped = result.Value!.Single(o => o.Identity.PackageId == "Suspeito.App");
        Assert.Equal(PackageUpdateStatus.Skipped, skipped.Status);
        Assert.Contains("old.example", skipped.Message);
        Assert.Contains("new.example", skipped.Message);
    }

    [Fact]
    public async Task UpdatesAnywayWhenTheInstallerHostWarningIsDisabled()
    {
        var provider = new FakeProvider(ProviderIds.WinGet, Upgrade("Suspeito.App", "Suspeito"));
        provider.HostChanged.Add("Suspeito.App");
        var settings = new FakeSettings(new AppSettings
        {
            AutoUpdate = new AutoUpdateSettings { Enabled = true },
            Packages = new PackageSettings { DisableInstallerHostChangeWarning = true },
        });
        var updater = BuildUpdater(provider, settings, new FakeNotifications());

        await updater.RunAsync();

        Assert.Equal(["Suspeito.App"], provider.UpgradedIds);
    }

    [Fact]
    public async Task ManagerMinimumAgeOverridesTheGlobalOne()
    {
        var now = new DateTimeOffset(2026, 6, 30, 12, 0, 0, TimeSpan.Zero);
        var provider = new FakeProvider(ProviderIds.WinGet, Upgrade("Recente.App", "Recente"));
        provider.ReleaseDates["Recente.App"] = now.AddDays(-2).ToString("O");
        var settings = new FakeSettings(new AppSettings
        {
            AutoUpdate = new AutoUpdateSettings { Enabled = true },
            Packages = new PackageSettings
            {
                MinimumUpdateAge = "7",
                ManagerMinimumUpdateAge = new Dictionary<string, string> { [ProviderIds.WinGet] = "none" },
            },
        });
        var updater = BuildUpdater(provider, settings, new FakeNotifications(), clock: new FixedClock(now));

        await updater.RunAsync();

        Assert.Equal(["Recente.App"], provider.UpgradedIds);
        Assert.Equal(0, provider.DetailsRequests);
    }

    [Fact]
    public async Task ManagerMinimumAgeAppliesEvenWithoutAGlobalOne()
    {
        var now = new DateTimeOffset(2026, 6, 30, 12, 0, 0, TimeSpan.Zero);
        var provider = new FakeProvider(ProviderIds.WinGet, Upgrade("Recente.App", "Recente"));
        provider.ReleaseDates["Recente.App"] = now.AddDays(-2).ToString("O");
        var settings = new FakeSettings(new AppSettings
        {
            AutoUpdate = new AutoUpdateSettings { Enabled = true },
            Packages = new PackageSettings { ManagerMinimumUpdateAge = new Dictionary<string, string> { [ProviderIds.WinGet] = "7" } },
        });
        var updater = BuildUpdater(provider, settings, new FakeNotifications(), clock: new FixedClock(now));

        var result = await updater.RunAsync();

        Assert.Empty(provider.UpgradedIds);
        Assert.Equal(PackageUpdateStatus.Skipped, result.Value!.Single().Status);
    }

    [Fact]
    public async Task WithoutMinimumAgeNeverQueriesReleaseDates()
    {
        var provider = new FakeProvider(ProviderIds.WinGet, Upgrade("A.One", "One"));
        provider.ReleaseDates["A.One"] = DateTimeOffset.UtcNow.ToString("O");
        var updater = BuildUpdater(provider, Enabled(), new FakeNotifications());

        await updater.RunAsync();

        Assert.Equal(["A.One"], provider.UpgradedIds);
        Assert.Equal(0, provider.DetailsRequests);
    }

    [Fact]
    public async Task DoesNothingWhenAutoUpdateIsDisabled()
    {
        var provider = new FakeProvider(ProviderIds.WinGet, Upgrade("Git.Git", "Git"));
        var updater = BuildUpdater(provider, new FakeSettings(new AppSettings()), new FakeNotifications());

        var result = await updater.RunAsync();

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
        Assert.Empty(provider.UpgradedIds);
    }

    [Fact]
    public async Task ContinuesAfterFailureRecordsHistoryAndNotifiesWarning()
    {
        var provider = new FakeProvider(ProviderIds.WinGet, Upgrade("A.One", "One"), Upgrade("B.Two", "Two"))
        {
            UpgradeFailures = new HashSet<string> { "A.One" },
        };
        var notifications = new FakeNotifications();
        var history = new AutoUpdateHistoryStore(Path.Combine(_root, "autoupdate-history.json"));
        var updater = BuildUpdater(provider, Enabled(), notifications, history);

        var result = await updater.RunAsync();

        Assert.Equal(OperationStatus.PartialSuccess, result.Status);
        Assert.Equal(["A.One", "B.Two"], provider.UpgradedIds);
        var entries = await history.LoadAsync();
        Assert.Equal(2, entries.Count);
        Assert.Contains(entries, e => e.PackageId == "A.One" && e.Status == nameof(PackageUpdateStatus.Failed));
        Assert.Single(notifications.Sent);
        Assert.Equal(NotificationSeverity.Warning, notifications.Sent[0].Severity);
        Assert.Equal(PackageAutoUpdater.NotificationTag, notifications.Sent[0].Tag);
    }

    [Fact]
    public async Task WaitsForInstallerBeforeEachUpgrade()
    {
        var provider = new FakeProvider(ProviderIds.WinGet, Upgrade("A.One", "One"), Upgrade("B.Two", "Two"));
        var waits = 0;
        var updater = BuildUpdater(provider, Enabled(), new FakeNotifications(),
            waitForInstaller: _ => { waits++; return Task.CompletedTask; });

        await updater.RunAsync();

        Assert.Equal(2, waits);
    }

    [Fact]
    public void IgnoreListMatchesIdOrProviderQualifiedId()
    {
        var ignored = new HashSet<string>(["Git.Git", $"{ProviderIds.Chocolatey}:git"], StringComparer.OrdinalIgnoreCase);

        Assert.True(PackageAutoUpdater.IsIgnored(ignored, new PackageIdentity(ProviderIds.WinGet, "Git.Git")));
        Assert.True(PackageAutoUpdater.IsIgnored(ignored, new PackageIdentity(ProviderIds.Chocolatey, "git")));
        Assert.False(PackageAutoUpdater.IsIgnored(ignored, new PackageIdentity(ProviderIds.WinGet, "git")));
    }

    [Fact]
    public async Task ScheduledRunIsDispatchedThroughSchedulerRunner()
    {
        var provider = new FakeProvider(ProviderIds.WinGet, Upgrade("A.One", "One"));
        var updater = BuildUpdater(provider, Enabled(), new FakeNotifications());
        var scheduler = new SchedulerService(
            new MaintenanceScheduleStore(Path.Combine(_root, "schedule.json")),
            new WindowsTaskRegistrar(new Core.Process.ProcessRunner()),
            new BackgroundEfficiencyGuard(new NoEfficiency(), new BatteryProbe(PowerSource.Ac)),
            runners: [updater]);

        var result = await scheduler.RunAsync(MaintenanceTaskKind.AutoUpdatePackages, background: false);

        Assert.True(result.IsSuccess);
        Assert.Equal(["A.One"], provider.UpgradedIds);
    }

    private PackageAutoUpdater BuildUpdater(
        FakeProvider provider,
        ISettingsStore settings,
        INotificationService notifications,
        AutoUpdateHistoryStore? history = null,
        Func<CancellationToken, Task>? waitForInstaller = null,
        Func<InstalledPackage, bool>? isIgnoredByUser = null,
        TimeProvider? clock = null)
    {
        var registry = new ProviderRegistry();
        registry.Register(provider.ProviderId, () => provider);
        var orchestrator = new MultiProviderOrchestrator(registry);
        return new PackageAutoUpdater(
            orchestrator,
            settings,
            history ?? new AutoUpdateHistoryStore(Path.Combine(_root, "autoupdate-history.json")),
            notifications,
            waitForInstaller,
            clock,
            isIgnoredByUser: isIgnoredByUser);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static FakeSettings Enabled() => new(new AppSettings { AutoUpdate = new AutoUpdateSettings { Enabled = true } });

    private static InstalledPackage Upgrade(string id, string name) =>
        new(new PackageIdentity(ProviderIds.WinGet, id), name, "1.0.0", "2.0.0");

    private sealed class NoEfficiency : IProcessEfficiencyController
    {
        public OperationResult ApplyBackgroundMode() => OperationResult.Ok();
    }

    private sealed class BatteryProbe(PowerSource source) : IPowerStatusProbe
    {
        public OperationResult<PowerSource> Query() => OperationResults.Ok(source);
    }
}

public sealed class AppSelfUpdaterTests : IDisposable
{
    private static readonly string Sha = new('a', 64);

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wp-selfupdate-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task CheckReportsNewerVersionAndIgnoresEqualVersion()
    {
        var newer = BuildUpdater(new FakeFeed(Release("v2.0.0", Sha)), new FakeDownloads(), new FakeInstaller(), Idle(), new Version(1, 0, 0, 0));
        var same = BuildUpdater(new FakeFeed(Release("1.0.0", Sha)), new FakeDownloads(), new FakeInstaller(), Idle(), new Version(1, 0, 0, 0));

        var newerCheck = await newer.Updater.CheckAsync();
        var sameCheck = await same.Updater.CheckAsync();

        Assert.True(newerCheck.Value!.UpdateAvailable);
        Assert.Equal("2.0.0", newerCheck.Value.LatestVersion);
        Assert.False(sameCheck.Value!.UpdateAvailable);
    }

    [Fact]
    public async Task EtagCacheIsSentBackAndReusedOnNotModified()
    {
        var feed = new FakeFeed(
            Release("2.0.0", Sha) with { ETag = "\"v2\"" },
            new ReleaseFetch(NotModified: true, Release: null, ETag: "\"v2\""));
        var cache = new ReleaseCacheStore(Path.Combine(_root, "update-cache.json"));
        var updater = new AppSelfUpdater(feed, cache, new FakeDownloads(), new IdleSelfUpdateGate(new FixedProbe(UpdateActivityState.Idle)),
            new FakeInstaller(), Enabled(), new Version(1, 0, 0), Path.Combine(_root, "update"));

        var first = await updater.CheckAsync();
        var second = await updater.CheckAsync();

        Assert.Null(feed.SeenEtags[0]);
        Assert.Equal("\"v2\"", feed.SeenEtags[1]);
        Assert.True(first.Value!.UpdateAvailable);
        Assert.True(second.Value!.UpdateAvailable);
        Assert.Equal("2.0.0", second.Value.LatestVersion);
    }

    [Fact]
    public async Task ApplyRefusesReleaseWithoutSha256AndNeverDownloads()
    {
        var downloads = new FakeDownloads();
        var swapper = new FakeInstaller();
        var built = BuildUpdater(new FakeFeed(Release("2.0.0", sha: null)), downloads, swapper, Idle(), new Version(1, 0, 0));

        var result = await built.Updater.ApplyAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
        Assert.Empty(downloads.Requests);
        Assert.Empty(swapper.Scheduled);
    }

    [Fact]
    public async Task ApplyDownloadsWithMandatoryHashAndSchedulesSwapWhenIdle()
    {
        var downloads = new FakeDownloads();
        var swapper = new FakeInstaller();
        var notifications = new FakeNotifications();
        var built = BuildUpdater(new FakeFeed(Release("2.0.0", Sha)), downloads, swapper, Idle(), new Version(1, 0, 0), notifications);

        var result = await built.Updater.ApplyAsync();

        Assert.True(result.IsSuccess);
        var request = Assert.Single(downloads.Requests);
        Assert.Equal(Sha, request.ExpectedSha256);
        Assert.Equal(request.DestinationPath, swapper.Scheduled.Single());
        Assert.Single(notifications.Sent);
    }

    [Theory]
    [InlineData(UpdateActivityState.InstallerBusy)]
    [InlineData(UpdateActivityState.OtherWinProvisionRunning)]
    [InlineData(UpdateActivityState.Unknown)]
    public async Task GateBlocksDownloadAndSwapWhenSystemIsNotIdle(UpdateActivityState state)
    {
        var downloads = new FakeDownloads();
        var swapper = new FakeInstaller();
        var updater = new AppSelfUpdater(new FakeFeed(Release("2.0.0", Sha)), new ReleaseCacheStore(Path.Combine(_root, "c.json")),
            downloads, new IdleSelfUpdateGate(new FixedProbe(state)), swapper, Enabled(), new Version(1, 0, 0), Path.Combine(_root, "update"));

        var result = await updater.ApplyAsync();

        Assert.False(result.IsSuccess);
        Assert.Empty(downloads.Requests);
        Assert.Empty(swapper.Scheduled);
    }

    [Fact]
    public async Task GateIsRechecksBeforeSwapAndDiscardsStagedFile()
    {
        var downloads = new FakeDownloads();
        var swapper = new FakeInstaller();
        var probe = new SequenceProbe(UpdateActivityState.Idle, UpdateActivityState.OtherWinProvisionRunning);
        var updater = new AppSelfUpdater(new FakeFeed(Release("2.0.0", Sha)), new ReleaseCacheStore(Path.Combine(_root, "c.json")),
            downloads, new IdleSelfUpdateGate(probe), swapper, Enabled(), new Version(1, 0, 0), Path.Combine(_root, "update"));

        var result = await updater.ApplyAsync();

        Assert.False(result.IsSuccess);
        Assert.Empty(swapper.Scheduled);
    }

    [Fact]
    public async Task ScheduledRunRespectsAutoUpdateDisabled()
    {
        var downloads = new FakeDownloads();
        var updater = new AppSelfUpdater(new FakeFeed(Release("2.0.0", Sha)), new ReleaseCacheStore(Path.Combine(_root, "c.json")),
            downloads, new IdleSelfUpdateGate(new FixedProbe(UpdateActivityState.Idle)), new FakeInstaller(),
            new FakeSettings(new AppSettings()), new Version(1, 0, 0), Path.Combine(_root, "update"));

        var result = await ((IMaintenanceTaskRunner)updater).RunAsync(background: true);

        Assert.True(result.IsSuccess);
        Assert.Empty(downloads.Requests);
    }

    [Fact]
    public async Task SwapperRejectsPathsThatWouldBreakCommandLine()
    {
        var swapper = new MsiSelfUpdateInstaller();

        var result = await swapper.ScheduleInstallAsync(@"C:\x""y\new.msi");

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
    }

    [Fact]
    public async Task GitHubFeedHandlesEtagNotModifiedAndMissingChecksum()
    {
        var json = """
            {"tag_name":"v3.1.0","assets":[
              {"name":"WinProvisionStore-3.1.0-x64.msi","browser_download_url":"https://example.invalid/w.msi","size":1234}
            ]}
            """;
        var handler = new StubHandler(request =>
        {
            if (request.Headers.TryGetValues("If-None-Match", out var values) && values.Contains("\"v3\""))
                return new HttpResponseMessage(HttpStatusCode.NotModified);

            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
            response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"v3\"");
            return response;
        });
        var feed = new GitHubReleaseFeed(new HttpClient(handler), new Uri("https://api.example.invalid/releases/latest"));

        var fresh = await feed.FetchLatestAsync(null);
        var cached = await feed.FetchLatestAsync("\"v3\"");

        Assert.True(fresh.IsSuccess);
        Assert.Equal("3.1.0", fresh.Value!.Release!.Version);
        Assert.Null(fresh.Value.Release.Sha256);
        Assert.True(cached.Value!.NotModified);
    }

    [Fact]
    public async Task GitHubFeedPicksTheNewestPrereleaseWithInstaller()
    {
        var json = """
            [
              {"tag_name":"v9.0.0","draft":true,"assets":[{"name":"WinProvisionStore-9.0.0-x64.msi","browser_download_url":"https://example.invalid/d.msi"}]},
              {"tag_name":"v8.0.0","assets":[{"name":"outro.exe","browser_download_url":"https://example.invalid/o.exe"}]},
              {"tag_name":"v2.0.0","body":"notas","assets":[{"name":"WinProvisionStore-2.0.0-x64.msi","browser_download_url":"https://example.invalid/b.msi"}]}
            ]
            """;
        Uri? asked = null;
        var handler = new StubHandler(request =>
        {
            asked = request.RequestUri;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        });
        var feed = new GitHubReleaseFeed(new HttpClient(handler), new Uri("https://api.example.invalid/releases/latest"),
            _ => Task.FromResult(true));

        var result = await feed.FetchLatestAsync(null);

        Assert.Equal("?per_page=20", asked!.Query);
        Assert.Equal("2.0.0", result.Value!.Release!.Version);
        Assert.Equal("notas", result.Value.Release.Notes);
    }

    [Fact]
    public async Task UnconfiguredFeedFailsWithInstructions()
    {
        var result = await new UnconfiguredReleaseFeed().FetchLatestAsync(null);

        Assert.Equal(OperationErrorCode.NotSupported, result.ErrorCode);
        Assert.Contains("WINPROVISION_RELEASE_API", result.Message);
    }

    private (AppSelfUpdater Updater, FakeDownloads Downloads, FakeInstaller Swapper) BuildUpdater(
        IReleaseFeed feed,
        FakeDownloads downloads,
        FakeInstaller swapper,
        IdleSelfUpdateGate gate,
        Version current,
        INotificationService? notifications = null) =>
        (new AppSelfUpdater(feed, new ReleaseCacheStore(Path.Combine(_root, "c.json")), downloads, gate, swapper,
            Enabled(), current, Path.Combine(_root, "update"), notifications), downloads, swapper);

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, true)]
    public async Task ScheduledRunFollowsOnlyTheSelfUpdateSetting(bool packages, bool self, bool updates)
    {
        var swapper = new FakeInstaller();
        var settings = new FakeSettings(new AppSettings
        {
            AutoUpdate = new AutoUpdateSettings { Enabled = packages, SelfUpdateEnabled = self },
        });
        var updater = new AppSelfUpdater(new FakeFeed(Release("2.0.0", Sha)), new ReleaseCacheStore(Path.Combine(_root, "c.json")),
            new FakeDownloads(), Idle(), swapper, settings, new Version(1, 0, 0), Path.Combine(_root, "update"));

        var result = await updater.RunAsync(background: true);

        Assert.True(result.IsSuccess);
        Assert.Equal(updates, swapper.Scheduled.Count == 1);
    }

    private static IdleSelfUpdateGate Idle() => new(new FixedProbe(UpdateActivityState.Idle));

    private static FakeSettings Enabled() => new(new AppSettings { AutoUpdate = new AutoUpdateSettings { SelfUpdateEnabled = true } });

    private static ReleaseFetch Release(string version, string? sha) =>
        new(NotModified: false, new AppRelease(version, new Uri("https://example.invalid/winprovision.exe"), sha, 1234), ETag: null);
}

internal sealed class FakeProvider(string providerId, params InstalledPackage[] upgrades) : IPackageProvider, IPackageDetailsProvider, IPackageInstallerHostProvider
{
    /// <summary>Ids cujo instalador mudou de host; os demais não têm mudança.</summary>
    public HashSet<string> HostChanged { get; } = [];

    public Task<OperationResult<InstallerHostChange?>> CheckInstallerHostChangeAsync(
        PackageIdentity identity, string installedVersion, string newVersion, CancellationToken cancellationToken = default) =>
        Task.FromResult(OperationResults.Ok<InstallerHostChange?>(
            HostChanged.Contains(identity.PackageId) ? new InstallerHostChange(["old.example"], ["new.example"]) : null));

    public string ProviderId { get; } = providerId;

    /// <summary>Data de lançamento devolvida nos detalhes, por id de pacote; ausente = provedor sem data.</summary>
    public Dictionary<string, string> ReleaseDates { get; } = [];

    public int DetailsRequests { get; private set; }

    public Task<OperationResult<PackageDetails>> GetDetailsAsync(PackageIdentity identity, CancellationToken cancellationToken = default)
    {
        DetailsRequests++;
        return Task.FromResult(OperationResults.Ok(new PackageDetails(identity, identity.PackageId, "2.0.0")
        {
            ReleaseDate = ReleaseDates.GetValueOrDefault(identity.PackageId),
        }));
    }

    public Task<OperationResult<IReadOnlyList<string>>> ListVersionsAsync(PackageIdentity identity, CancellationToken cancellationToken = default) =>
        Task.FromResult(OperationResults.Ok<IReadOnlyList<string>>([]));

    public List<string> UpgradedIds { get; } = [];

    public HashSet<string> UpgradeFailures { get; init; } = [];

    public Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(OperationResults.Ok(true));

    public Task<OperationResult<IReadOnlyList<PackageSearchResult>>> SearchAsync(string query, int limit = 25, CancellationToken cancellationToken = default) =>
        Task.FromResult(OperationResults.Ok<IReadOnlyList<PackageSearchResult>>([]));

    public Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetInstalledAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(OperationResults.Ok<IReadOnlyList<InstalledPackage>>([]));

    public Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetUpgradesAsync(bool includeUnknown = false, CancellationToken cancellationToken = default) =>
        Task.FromResult(OperationResults.Ok<IReadOnlyList<InstalledPackage>>(upgrades));

    public Task<OperationResult> InstallAsync(InstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(OperationResult.Ok());

    public Task<OperationResult> UpgradeAsync(InstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        UpgradedIds.Add(request.Identity.PackageId);
        return Task.FromResult(UpgradeFailures.Contains(request.Identity.PackageId)
            ? OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit, "falha simulada")
            : OperationResult.Ok());
    }

    public Task<OperationResult> UninstallAsync(UninstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(OperationResult.Ok());
}

internal sealed class FakeSettings(AppSettings value) : ISettingsStore
{
    public Task<OperationResult<AppSettings>> LoadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(OperationResults.Ok(value));

    public Task<OperationResult> SaveAsync(AppSettings settings, CancellationToken cancellationToken = default) =>
        Task.FromResult(OperationResult.Ok());

    public Task<OperationResult> ExportAsync(string destinationPath, CancellationToken cancellationToken = default) =>
        Task.FromResult(OperationResult.Ok());

    public Task<OperationResult<AppSettings>> ImportAsync(string sourcePath, CancellationToken cancellationToken = default) =>
        Task.FromResult(OperationResults.Ok(value));
}

internal sealed class FakeNotifications : INotificationService
{
    public List<AppNotification> Sent { get; } = [];

    public Task<OperationResult<NotificationOutcome>> NotifyAsync(AppNotification notification, CancellationToken cancellationToken = default)
    {
        Sent.Add(notification);
        return Task.FromResult(OperationResults.Ok(NotificationOutcome.Delivered));
    }
}

internal sealed class FakeFeed : IReleaseFeed
{
    private readonly Queue<ReleaseFetch> _responses;

    public FakeFeed(params ReleaseFetch[] responses)
    {
        _responses = new Queue<ReleaseFetch>(responses);
    }

    public List<string?> SeenEtags { get; } = [];

    public Task<OperationResult<ReleaseFetch>> FetchLatestAsync(string? etag, CancellationToken cancellationToken = default)
    {
        SeenEtags.Add(etag);
        return Task.FromResult(OperationResults.Ok(_responses.Count > 0 ? _responses.Dequeue() : _responses.Last()));
    }
}

internal sealed class FakeDownloads : IDownloadService
{
    public List<DownloadRequest> Requests { get; } = [];

    public Task<OperationResult> DownloadAsync(DownloadRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        Requests.Add(request);
        return Task.FromResult(OperationResult.Ok());
    }
}

internal sealed class FakeInstaller : ISelfUpdateInstaller
{
    public List<string> Scheduled { get; } = [];

    public Task<OperationResult> ScheduleInstallAsync(string msiPath, CancellationToken cancellationToken = default)
    {
        Scheduled.Add(msiPath);
        return Task.FromResult(OperationResult.Ok("agendado"));
    }
}

internal sealed class FixedProbe(UpdateActivityState state) : IUpdateActivityProbe
{
    public UpdateActivityState Query() => state;
}

internal sealed class SequenceProbe(params UpdateActivityState[] states) : IUpdateActivityProbe
{
    private int _index;

    public UpdateActivityState Query() => states[Math.Min(_index++, states.Length - 1)];
}

internal sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(respond(request));
}
