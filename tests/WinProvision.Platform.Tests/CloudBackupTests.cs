using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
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
    private const string Token = "gho_secret_value_123";
    private const string GistId = "gist-secret-id";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wp-cloudbackup-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task DeviceFlowStoresTokenOnlyInSecretsAndShowsTheUserCode()
    {
        var polls = 0;
        var http = new RouteHandler((request, _) => request.RequestUri!.AbsolutePath switch
        {
            "/login/device/code" => Json(new { device_code = "dev-1", user_code = "ABCD-1234", verification_uri = "https://github.com/login/device", expires_in = 900, interval = 1 }),
            "/login/oauth/access_token" when Interlocked.Increment(ref polls) == 1 => Json(new { error = "authorization_pending" }),
            "/login/oauth/access_token" => Json(new { access_token = Token, token_type = "bearer" }),
            "/user" => Json(new { login = "octocat" }),
            _ => Status(HttpStatusCode.NotFound),
        });
        var harness = Build(http);
        string? shownCode = null;

        var result = await harness.Service.LoginWithDeviceAsync(prompt => shownCode = prompt.UserCode, CancellationToken.None);

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal("ABCD-1234", shownCode);
        Assert.Equal(Token, harness.Secrets.Values[CloudBackupService.TokenSecretName]);
        Assert.Null(harness.Settings.Current.CloudBackup.GistId);
        Assert.Equal(2, polls);
    }

    [Fact]
    public async Task DeviceFlowReportsDeniedAuthorizationWithoutSavingAnything()
    {
        var http = new RouteHandler((request, _) => request.RequestUri!.AbsolutePath switch
        {
            "/login/device/code" => Json(new { device_code = "dev-1", user_code = "ABCD-1234", verification_uri = "https://github.com/login/device", expires_in = 900, interval = 1 }),
            _ => Json(new { error = "access_denied" }),
        });
        var harness = Build(http);

        var result = await harness.Service.LoginWithDeviceAsync(_ => { }, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.Cancelled, result.ErrorCode);
        Assert.Empty(harness.Secrets.Values);
    }

    [Fact]
    public async Task InvalidPatIsRejectedAndNotStored()
    {
        var http = new RouteHandler((_, _) => Status(HttpStatusCode.Unauthorized));
        var harness = Build(http);

        var result = await harness.Service.LoginWithTokenAsync("bad-token", CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
        Assert.DoesNotContain("bad-token", result.Message ?? string.Empty);
        Assert.Empty(harness.Secrets.Values);
    }

    [Fact]
    public async Task PushCreatesPrivateGistWithoutTokenOrLocalGistId()
    {
        var http = new RouteHandler((request, _) => request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/gists"
            ? Json(new { id = "new-gist" })
            : Status(HttpStatusCode.NotFound));
        var harness = Build(http, initial: new AppSettings { CloudBackup = new CloudBackupSettings { GistId = null } });
        harness.Secrets.Values[CloudBackupService.TokenSecretName] = Token;

        var result = await harness.Service.GistPushAsync(CancellationToken.None);

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal("new-gist", result.Value);
        Assert.Equal("new-gist", harness.Settings.Current.CloudBackup.GistId);

        var body = Assert.Single(http.Calls).Body;
        Assert.Contains("\"public\":false", body.Replace(" ", string.Empty));
        Assert.Contains("packages.ubundle", body);
        Assert.Contains("settings.json", body);
        Assert.Contains("manifest.json", body);
        Assert.DoesNotContain(Token, body);
    }

    [Fact]
    public async Task PushUpdatesExistingGistAndRemovesOnlyStaleManagedFiles()
    {
        var http = new RouteHandler((request, _) => (request.Method.Method, request.RequestUri!.AbsolutePath) switch
        {
            ("GET", "/gists/" + GistId) => Json(GistDocument(GistId, new Dictionary<string, string>
            {
                ["profile-old.json"] = "{}",
                ["notes.txt"] = "alheio",
                ["settings.json"] = "{}",
            })),
            ("PATCH", "/gists/" + GistId) => Json(new { id = GistId }),
            _ => Status(HttpStatusCode.NotFound),
        });
        var harness = Build(http, initial: new AppSettings { CloudBackup = new CloudBackupSettings { GistId = GistId } });
        harness.Secrets.Values[CloudBackupService.TokenSecretName] = Token;

        var result = await harness.Service.GistPushAsync(CancellationToken.None);

        Assert.True(result.IsSuccess, result.Message);
        var patch = http.Calls.Single(call => call.Method == "PATCH").Body;
        var files = JsonNode.Parse(patch)!["files"]!.AsObject();
        Assert.True(files.ContainsKey("profile-old.json"));
        Assert.Null(files["profile-old.json"]);
        Assert.False(files.ContainsKey("notes.txt"));
        Assert.NotNull(files["settings.json"]);
    }

    [Fact]
    public async Task PullRestoresBackupKeepsLocalGistIdAndSavesSnapshotFirst()
    {
        var remote = BackupFiles(new AppSettings { AutoUpdate = new AutoUpdateSettings { Enabled = true } },
            BundleJson("Git.Git"), ("profile-work.json", "{\"name\":\"work\"}"));
        var http = new RouteHandler((request, _) => request.RequestUri!.AbsolutePath == "/gists/" + GistId
            ? Json(GistDocument(GistId, remote))
            : Status(HttpStatusCode.NotFound));
        var harness = Build(http, initial: new AppSettings
        {
            AutoUpdate = new AutoUpdateSettings { Enabled = false },
            CloudBackup = new CloudBackupSettings { GistId = GistId },
        });
        harness.Secrets.Values[CloudBackupService.TokenSecretName] = Token;

        var result = await harness.Service.GistPullAsync(CancellationToken.None);

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(1, result.Value!.ProfileCount);
        Assert.True(harness.Settings.Current.AutoUpdate.Enabled);
        Assert.Equal(GistId, harness.Settings.Current.CloudBackup.GistId);
        Assert.Equal("{\"name\":\"work\"}", File.ReadAllText(Path.Combine(harness.ProfilesDir, "work.json")));
        Assert.True(File.Exists(result.Value.PackagesBundlePath));

        var snapshot = Assert.Single(Directory.EnumerateFiles(harness.SnapshotDir));
        var document = JsonSerializer.Deserialize(File.ReadAllBytes(snapshot), CloudBackupJsonContext.Default.LocalBackupDocument)!;
        Assert.False(CloudBackupPayload.ParseSettings(document.Files["settings.json"])!.AutoUpdate.Enabled);
    }

    [Fact]
    public async Task TamperedBackupIsRejectedBeforeAnyChange()
    {
        var remote = BackupFiles(new AppSettings { AutoUpdate = new AutoUpdateSettings { Enabled = true } }, BundleJson("Git.Git"));
        remote["settings.json"] += " "; // altera o conteúdo sem atualizar o manifesto
        var path = Path.Combine(_root, "tampered.json");
        Directory.CreateDirectory(_root);
        await LocalBackupManager.WriteAtomicAsync(path, new LocalBackupDocument(1, remote), CancellationToken.None);
        var harness = Build(new RouteHandler((_, _) => Status(HttpStatusCode.NotFound)),
            initial: new AppSettings { AutoUpdate = new AutoUpdateSettings { Enabled = false } });

        var result = await harness.Service.LocalPullAsync(path, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.HashMismatch, result.ErrorCode);
        Assert.False(harness.Settings.Current.AutoUpdate.Enabled);
        Assert.False(Directory.Exists(harness.SnapshotDir) && Directory.EnumerateFiles(harness.SnapshotDir).Any());
    }

    [Fact]
    public async Task FailedApplyIsRolledBackToTheSnapshot()
    {
        var remote = BackupFiles(new AppSettings { AutoUpdate = new AutoUpdateSettings { Enabled = true } }, BundleJson("Git.Git"));
        var path = Path.Combine(_root, "remote.json");
        Directory.CreateDirectory(_root);
        await LocalBackupManager.WriteAtomicAsync(path, new LocalBackupDocument(1, remote), CancellationToken.None);
        var harness = Build(new RouteHandler((_, _) => Status(HttpStatusCode.NotFound)),
            initial: new AppSettings { AutoUpdate = new AutoUpdateSettings { Enabled = false }, CloudBackup = new CloudBackupSettings { GistId = GistId } });
        harness.Settings.FailNextSaves = 1;

        var result = await harness.Service.LocalPullAsync(path, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("reaplicado", result.Message ?? string.Empty);
        Assert.False(harness.Settings.Current.AutoUpdate.Enabled);
        Assert.Equal(GistId, harness.Settings.Current.CloudBackup.GistId);
    }

    [Fact]
    public async Task LocalBackupNeverContainsTokenOrGistId()
    {
        var harness = Build(new RouteHandler((_, _) => Status(HttpStatusCode.NotFound)),
            initial: new AppSettings { CloudBackup = new CloudBackupSettings { GistId = GistId } });
        harness.Secrets.Values[CloudBackupService.TokenSecretName] = Token;
        var path = Path.Combine(_root, "backup.json");

        var result = await harness.Service.LocalPushAsync(path, CancellationToken.None);

        Assert.True(result.IsSuccess, result.Message);
        var content = File.ReadAllText(path);
        Assert.DoesNotContain(Token, content);
        Assert.DoesNotContain(GistId, content);
    }

    [Fact]
    public async Task ManagedFileNamesCannotEscapeTheProfilesFolder()
    {
        var remote = BackupFiles(new AppSettings(), BundleJson("Git.Git"), ("profile-..\\..\\evil.json", "{}"));
        var path = Path.Combine(_root, "evil.json");
        Directory.CreateDirectory(_root);
        await LocalBackupManager.WriteAtomicAsync(path, new LocalBackupDocument(1, remote), CancellationToken.None);
        var harness = Build(new RouteHandler((_, _) => Status(HttpStatusCode.NotFound)));

        var result = await harness.Service.LocalPullAsync(path, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
        Assert.False(Directory.Exists(harness.ProfilesDir) && Directory.EnumerateFiles(harness.ProfilesDir).Any());
    }

    [Fact]
    public async Task LocalSnapshotsRotateKeepingTheFiveNewest()
    {
        var manager = new LocalBackupManager(Path.Combine(_root, "snapshots"));
        var document = new LocalBackupDocument(1, new Dictionary<string, string> { ["settings.json"] = "{}" });
        var start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        for (var i = 0; i < 7; i++)
            await manager.CreateSnapshotAsync(document, start.AddMinutes(i), CancellationToken.None);

        var kept = manager.List();
        Assert.Equal(LocalBackupManager.MaxSnapshots, kept.Count);
        Assert.Equal("snapshot-20260101T000600000Z.json", kept[0].Name);
    }

    [Fact]
    public async Task SchedulerRunnerDoesNothingWithoutLogin()
    {
        var http = new RouteHandler((_, _) => Status(HttpStatusCode.NotFound));
        var harness = Build(http);
        var runner = new CloudBackupRunner(harness.Service);

        var result = await runner.RunAsync(background: true, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(MaintenanceTaskKind.CloudBackup, runner.Kind);
        Assert.Empty(http.Calls);
    }

    private Harness Build(RouteHandler http, AppSettings? initial = null)
    {
        var settings = new FakeSettings(initial ?? new AppSettings());
        var secrets = new FakeSecrets();
        var packages = new FakePackages(BundleEntries("Git.Git"));
        var client = new HttpClient(http);
        var locations = new CloudBackupLocations(
            SnapshotDirectory: Path.Combine(_root, "snapshots"),
            ProfilesDirectory: Path.Combine(_root, "profiles"),
            RestoreDirectory: Path.Combine(_root, "restore"),
            DefaultLocalBackupPath: Path.Combine(_root, "backup.json"));
        var service = new CloudBackupService(
            settings,
            secrets,
            packages,
            new GitHubGistClient(client, new Uri("https://api.github.com/")),
            new GitHubDeviceAuthClient(client, "test-client", new Uri("https://github.com/"), (_, _) => Task.CompletedTask),
            new LocalBackupManager(locations.SnapshotDirectory),
            locations,
            "1.0.0-test",
            () => new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        return new Harness(service, settings, secrets, locations.SnapshotDirectory, locations.ProfilesDirectory);
    }

    private static Dictionary<string, string> BackupFiles(AppSettings settings, string bundleJson, params (string Name, string Content)[] profiles)
    {
        var files = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["settings.json"] = JsonSerializer.Serialize(settings, CloudBackupJsonContext.Default.AppSettings),
            ["packages.ubundle"] = bundleJson,
        };
        foreach (var (name, content) in profiles)
            files[name] = content;

        var manifest = new BackupManifest(1, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), "1.0.0-test",
            files.ToDictionary(entry => entry.Key, entry => CloudBackupPayload.Sha256Hex(entry.Value), StringComparer.Ordinal));
        files["manifest.json"] = JsonSerializer.Serialize(manifest, CloudBackupJsonContext.Default.BackupManifest);
        return files;
    }

    private static string BundleJson(params string[] ids) =>
        BundleText(BundleEntries(ids));

    private static IReadOnlyList<BundleEntry> BundleEntries(params string[] ids) =>
        ids.Select(id => new BundleEntry(ProviderIds.WinGet, id, id, "1.0", "winget")).ToList();

    private static string BundleText(IReadOnlyList<BundleEntry> entries)
    {
        using var buffer = new MemoryStream();
        PackageBundleCodec.Write(buffer, new PackageBundle(entries), BundleFormat.UniGetUI);
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static string GistDocument(string id, IReadOnlyDictionary<string, string> files)
    {
        var entries = files.Select(entry => KeyValuePair.Create(entry.Key, (JsonNode?)new JsonObject
        {
            ["filename"] = entry.Key,
            ["content"] = entry.Value,
            ["truncated"] = false,
            ["size"] = Encoding.UTF8.GetByteCount(entry.Value),
        }));
        return new JsonObject { ["id"] = id, ["files"] = new JsonObject(entries) }.ToJsonString();
    }

    private static HttpResponseMessage Json(object body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Status(HttpStatusCode status) => new(status);

    private sealed record Harness(
        CloudBackupService Service,
        FakeSettings Settings,
        FakeSecrets Secrets,
        string SnapshotDir,
        string ProfilesDir);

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

    private sealed class FakeSettings(AppSettings initial) : ISettingsStore
    {
        public AppSettings Current { get; private set; } = initial;

        public int FailNextSaves { get; set; }

        public Task<OperationResult<AppSettings>> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(Current));

        public Task<OperationResult> SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            if (FailNextSaves > 0)
            {
                FailNextSaves--;
                return Task.FromResult(OperationResult.Fail(OperationErrorCode.Unknown, "falha simulada ao gravar."));
            }

            Current = settings;
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> ExportAsync(string destinationPath, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());

        public Task<OperationResult<AppSettings>> ImportAsync(string sourcePath, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(Current));
    }

    private sealed class FakeSecrets : ISecureSettingsStore
    {
        public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);

        public Task<OperationResult<string?>> GetSecretAsync(string name, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok<string?>(Values.GetValueOrDefault(name)));

        public Task<OperationResult> SetSecretAsync(string name, string value, CancellationToken cancellationToken = default)
        {
            Values[name] = value;
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> RemoveSecretAsync(string name, CancellationToken cancellationToken = default)
        {
            Values.Remove(name);
            return Task.FromResult(OperationResult.Ok());
        }
    }

    private sealed class FakePackages(IReadOnlyList<BundleEntry> entries) : IBackupPackageSource
    {
        public Task<OperationResult<WinProvision.Engine.Base.Bundles.PackageBundle>> SnapshotPackagesAsync(CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok(new WinProvision.Engine.Base.Bundles.PackageBundle(entries)));
    }
}
