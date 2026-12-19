using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using WinProvision.Contracts.Auth;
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
    private const string Description = "WinProvision package backups - DO NOT RENAME OR MODIFY @[WINPROVISION_BACKUP_V1]";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wp-cloudbackup-{Guid.NewGuid():N}");
    private DateTime _now = new(2026, 1, 1, 10, 0, 0);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task LoginShowsTheDeviceCodeAndForgetsTheLegacyToken()
    {
        var harness = Build(new RouteHandler((_, _) => Status(HttpStatusCode.NotFound)));
        harness.Secrets.Values["github.token"] = Token;
        GitHubDeviceCode? shown = null;

        var result = await harness.Service.LoginAsync(code => shown = code, CancellationToken.None);

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal("ABCD-1234", shown!.UserCode);
        Assert.Empty(harness.Secrets.Values);
    }

    [Fact]
    public async Task FirstCloudBackupCreatesAPrivateGistWithOneFilePerDevice()
    {
        var http = new RouteHandler((request, _) => (request.Method.Method, request.RequestUri!.AbsolutePath) switch
        {
            ("GET", "/gists") => Json("[]"),
            ("POST", "/gists") => Json(new { id = "new-gist" }),
            ("PATCH", "/gists/new-gist") => Json(new { id = "new-gist" }),
            _ => Status(HttpStatusCode.NotFound),
        });
        var harness = Build(http, loggedIn: true);

        var result = await harness.Service.CloudBackupAsync(CancellationToken.None);

        Assert.True(result.IsSuccess, result.Message);
        Assert.Contains("\"public\":false", http.Calls.Single(call => call.Method == "POST").Body);
        var files = JsonNode.Parse(http.Calls.Single(call => call.Method == "PATCH").Body)!["files"]!.AsObject();
        var file = Assert.Single(files);
        Assert.Equal("@[PACKAGES] PC\\ana", file.Key);
        Assert.Contains("Git.Git", (string)file.Value!["content"]!);
        Assert.All(http.Calls, call => Assert.DoesNotContain(Token, call.Body));
    }

    [Fact]
    public async Task CloudBackupsAreListedByDeviceAndDownloaded()
    {
        var files = new Dictionary<string, string>
        {
            ["- WinProvision Package Backups"] = "leia",
            ["@[PACKAGES] PC\\ana"] = BundleJson("Git.Git"),
            ["@[PACKAGES] NOTE\\ana"] = BundleJson("Mozilla.Firefox"),
        };
        var http = new RouteHandler((request, _) => request.RequestUri!.AbsolutePath switch
        {
            "/gists" => Json("[" + Gist("other", "outro gist", new Dictionary<string, string>()) + "," + Gist("g1", Description, files) + "]"),
            "/gists/g1" => Json(Gist("g1", Description, files)),
            _ => Status(HttpStatusCode.NotFound),
        });
        var harness = Build(http, loggedIn: true);

        var listed = await harness.Service.ListCloudBackupsAsync(CancellationToken.None);
        var contents = await harness.Service.GetCloudBackupAsync("NOTE\\ana", CancellationToken.None);

        Assert.Equal(["NOTE\\ana", "PC\\ana"], listed.Value!.Select(entry => entry.Key));
        Assert.True(contents.IsSuccess, contents.Message);
        Assert.Contains("Mozilla.Firefox", contents.Value);
    }

    [Fact]
    public async Task CloudBackupRequiresLogin()
    {
        var http = new RouteHandler((_, _) => Status(HttpStatusCode.NotFound));
        var harness = Build(http);

        var result = await harness.Service.CloudBackupAsync(CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Empty(http.Calls);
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
        var secrets = new FakeSecrets();
        var directory = Path.Combine(_root, "local");
        var service = new CloudBackupService(
            new FakeSettings(initial ?? new AppSettings()),
            secrets,
            new FakePackages(BundleEntries("Git.Git")),
            GitHubApiClient.ForGitHub(new HttpClient(http)),
            new FakeAuth(loggedIn ? Token : null),
            directory,
            "PC\\ana",
            () => _now);
        return new Harness(service, secrets, directory);
    }

    private sealed class FakeAuth(string? token) : IGitHubAuthService
    {
        public bool IsConfigured => true;

        public Task<OperationResult<string>> GetTokenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(token is null
                ? OperationResults.Fail<string>(OperationErrorCode.InvalidArgument, "entre com o GitHub.")
                : OperationResults.Ok(token));

        public Task<OperationResult<GitHubDeviceCode>> BeginSignInAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(new GitHubDeviceCode(
                "device", "ABCD-1234", new Uri("https://github.com/login/device"), 5, DateTimeOffset.MaxValue)));

        public Task<OperationResult<GitHubUserProfile>> CompleteSignInAsync(
            GitHubDeviceCode code, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(new GitHubUserProfile("octocat")));

        public Task InvalidateAsync(string token, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<OperationResult<GitHubAuthState>> GetStateAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OperationResult<GitHubUserProfile>> GetProfileAsync(bool refresh = false, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OperationResult> SignOutAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private static string BundleJson(params string[] ids)
    {
        using var buffer = new MemoryStream();
        PackageBundleCodec.Write(buffer, new PackageBundle(BundleEntries(ids)), BundleFormat.UniGetUI);
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static List<BundleEntry> BundleEntries(params string[] ids) =>
        ids.Select(id => new BundleEntry(ProviderIds.WinGet, id, id, "1.0", "winget")).ToList();

    private static string Gist(string id, string description, IReadOnlyDictionary<string, string> files)
    {
        var entries = files.Select(entry => KeyValuePair.Create(entry.Key, (JsonNode?)new JsonObject
        {
            ["content"] = entry.Value,
            ["truncated"] = false,
            ["size"] = Encoding.UTF8.GetByteCount(entry.Value),
        }));
        return new JsonObject { ["id"] = id, ["description"] = description, ["files"] = new JsonObject(entries) }.ToJsonString();
    }

    private static HttpResponseMessage Json(object body) => Json(JsonSerializer.Serialize(body));

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Status(HttpStatusCode status) => new(status);

    private sealed record Harness(CloudBackupService Service, FakeSecrets Secrets, string LocalDirectory);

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
        public Task<OperationResult<PackageBundle>> SnapshotPackagesAsync(CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok(new PackageBundle(entries)));
    }
}
