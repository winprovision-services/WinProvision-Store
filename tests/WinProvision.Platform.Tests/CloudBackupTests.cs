using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using WinProvision.Contracts.Auth;
using WinProvision.Contracts.Gist;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Providers;
using WinProvision.Contracts.Scheduling;
using WinProvision.Contracts.Settings;
using WinProvision.Engine.Base.Bundles;
using WinProvision.Orchestration;
using WinProvision.Platform.CloudBackup;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class CloudBackupTests : IDisposable
{

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wp-cloudbackup-{Guid.NewGuid():N}");
    private DateTime _now = new(2026, 1, 1, 10, 0, 0);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task AutomaticSlotIsCreatedOnceAndThenUpdated()
    {
        var harness = Build(new RouteHandler((_, _) => Status(HttpStatusCode.NotFound)), loggedIn: true);

        await harness.Service.CloudBackupAsync(CancellationToken.None);
        await harness.Service.CloudBackupAsync(CancellationToken.None);

        Assert.Equal(["create Auto - PC", "update 1"], harness.Gists.Calls);
    }

    [Fact]
    public async Task LocalBackupWithoutTimestampReplacesASingleFile()
    {
        var harness = Build(new RouteHandler((_, _) => Status(HttpStatusCode.NotFound)));

        var first = await harness.Service.LocalBackupAsync(CancellationToken.None);
        var second = await harness.Service.LocalBackupAsync(CancellationToken.None);

        Assert.True(second.IsSuccess, second.Message);
        Assert.Equal(first.Value, second.Value);
        Assert.Single(Directory.EnumerateFiles(harness.LocalDirectory));
        Assert.Contains("Git.Git", File.ReadAllText(second.Value!));
    }

    [Fact]
    public async Task TimestampedBackupsKeepOnlyTheNewestAndLeaveOtherFilesAlone()
    {
        var harness = Build(new RouteHandler((_, _) => Status(HttpStatusCode.NotFound)), initial: new AppSettings
        {
            CloudBackup = new CloudBackupSettings { Timestamping = true, MaxLocalBackups = 2, LocalFileName = "meus" },
        });
        Directory.CreateDirectory(harness.LocalDirectory);
        File.WriteAllText(Path.Combine(harness.LocalDirectory, "meus favoritos.ubundle"), "{}");

        for (var i = 0; i < 4; i++)
        {
            await harness.Service.LocalBackupAsync(CancellationToken.None);
            _now = _now.AddMinutes(1);
        }

        Assert.Equal(
            ["meus 2026-01-01 10-02-00.ubundle", "meus 2026-01-01 10-03-00.ubundle", "meus favoritos.ubundle"],
            Directory.EnumerateFiles(harness.LocalDirectory).Select(Path.GetFileName).Order());
    }

    [Fact]
    public async Task SchedulerRunsOnlyTheEnabledBackups()
    {
        var http = new RouteHandler((_, _) => Status(HttpStatusCode.NotFound));
        var disabled = Build(http, loggedIn: true);
        var runner = new CloudBackupRunner(disabled.Service);

        Assert.True((await runner.RunAsync(background: true, CancellationToken.None)).IsSuccess);
        Assert.Equal(MaintenanceTaskKind.CloudBackup, runner.Kind);
        Assert.False(Directory.Exists(disabled.LocalDirectory));

        var local = Build(http, initial: new AppSettings
        {
            CloudBackup = new CloudBackupSettings { LocalEnabled = true, CloudEnabled = true },
        });
        Assert.True((await local.Service.RunAutomaticAsync(CancellationToken.None)).IsSuccess);
        Assert.Single(Directory.EnumerateFiles(local.LocalDirectory));
        Assert.Empty(http.Calls); // sem login, a nuvem é ignorada
    }

    private Harness Build(RouteHandler http, AppSettings? initial = null, bool loggedIn = false)
    {
        var gists = new FakeGists();
        var directory = Path.Combine(_root, "local");
        var service = new BackupService(
            new FakeSettings(initial ?? new AppSettings()),
            new FakePackages(BundleEntries("Git.Git")),
            new FakeAuth(loggedIn),
            gists,
            directory,
            "PC",
            () => _now);
        return new Harness(service, gists, directory);
    }

    private sealed class FakeGists : IGistBackupService
    {
        private readonly List<GistBackupSlot> _slots = [];

        public List<string> Calls { get; } = [];

        public Task<OperationResult<IReadOnlyList<GistBackupSlot>>> ListSlotsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<GistBackupSlot>>([.. _slots]));

        public Task<OperationResult<GistBackupSlot>> CreateBackupAsync(string name, GistBackupKind kind, CancellationToken cancellationToken = default)
        {
            Calls.Add($"create {name}");
            _slots.Add(new GistBackupSlot(1, "g", name, kind, DateTimeOffset.UnixEpoch, "2.0.0", 1, ""));
            return Task.FromResult(OperationResults.Ok(_slots[0]));
        }

        public Task<OperationResult<GistBackupSlot>> UpdateSlotAsync(int slotNumber, CancellationToken cancellationToken = default)
        {
            Calls.Add($"update {slotNumber}");
            return Task.FromResult(OperationResults.Ok(_slots[0]));
        }

        public Task<OperationResult<GistBackupPayload>> RestoreSlotAsync(int slotNumber, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<OperationResult> DeleteSlotAsync(int slotNumber, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeAuth(bool signedIn) : IGitHubAuthService
    {
        public bool IsConfigured => true;

        public Task<OperationResult<GitHubAuthState>> GetStateAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(signedIn ? GitHubAuthState.SignedIn : GitHubAuthState.SignedOut));

        public Task<OperationResult<GitHubDeviceCode>> BeginSignInAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OperationResult<GitHubUserProfile>> CompleteSignInAsync(GitHubDeviceCode code, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OperationResult<string>> GetTokenAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OperationResult<GitHubUserProfile>> GetProfileAsync(bool refresh = false, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<byte[]?> GetAvatarAsync(string url, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OperationResult> SignOutAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task InvalidateAsync(string token, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private static List<BundleEntry> BundleEntries(params string[] ids) =>
        ids.Select(id => new BundleEntry(ProviderIds.WinGet, id, id, "1.0", "winget")).ToList();

    private static HttpResponseMessage Status(HttpStatusCode status) => new(status);

    private sealed record Harness(BackupService Service, FakeGists Gists, string LocalDirectory);

    private sealed class RouteHandler(Func<HttpRequestMessage, string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(string Method, string Path, string Body)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Calls.Add((request.Method.Method, request.RequestUri!.AbsolutePath, body));
            return respond(request, body);
        }
    }

    private sealed class FakeSettings(AppSettings current) : ISettingsStore
    {
        public Task<OperationResult<AppSettings>> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(current));

        public Task<OperationResult> SaveAsync(AppSettings settings, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());

        public Task<OperationResult> ExportAsync(string destinationPath, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());

        public Task<OperationResult<AppSettings>> ImportAsync(string sourcePath, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(current));
    }

    private sealed class FakePackages(IReadOnlyList<BundleEntry> entries) : IBackupPackageSource
    {
        public Task<OperationResult<PackageBundle>> SnapshotPackagesAsync(CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok(new PackageBundle(entries)));
    }
}
