using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using WinProvision.Contracts.Auth;
using WinProvision.Contracts.Gist;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Engine.Base.Bundles;
using WinProvision.Orchestration;
using WinProvision.Platform.CloudBackup;
using WinProvision.Platform.Settings;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class GistBackupTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wp-gist-" + Guid.NewGuid().ToString("N"));
    private readonly FakeGitHub _github = new();
    private readonly FakeAuth _auth = new();
    private readonly JsonSettingsStore _settings;
    private readonly GitHubGistBackupService _service;

    public GistBackupTests()
    {
        _settings = new JsonSettingsStore(Path.Combine(_root, "settings.json"));
        _service = new GitHubGistBackupService(_auth, GitHubApiClient.ForGitHub(new HttpClient(_github)), _settings,
            new FakePackages(), _root, "2.0.0");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task ThreeSecretSlotsAndNoFourth()
    {
        foreach (var kind in new[] { GistBackupKind.Settings, GistBackupKind.Collections, GistBackupKind.Full })
            Assert.True((await _service.CreateBackupAsync(kind.ToString(), kind)).IsSuccess);

        var fourth = await _service.CreateBackupAsync("extra", GistBackupKind.Full);

        Assert.False(fourth.IsSuccess);
        Assert.Equal(3, _github.Gists.Count);
        Assert.All(_github.Gists.Values, gist => Assert.False(gist["public"]!.GetValue<bool>()));
        var slots = (await _service.ListSlotsAsync()).Value!;
        Assert.Equal([1, 2, 3], slots.Select(slot => slot.SlotNumber));
        Assert.Equal(["Settings", "Collections", "Full"], slots.Select(slot => slot.Name));
    }

    [Fact]
    public async Task UpdateAndDeleteTouchOnlyTheChosenSlot()
    {
        for (var i = 0; i < 3; i++)
            await _service.CreateBackupAsync($"b{i}", GistBackupKind.Collections);
        var before = _github.Snapshot();

        Assert.True((await _service.UpdateSlotAsync(2)).IsSuccess);
        var after = _github.Snapshot();
        Assert.Equal(before["g1"], after["g1"]);
        Assert.Equal(before["g3"], after["g3"]);
        Assert.NotEqual(before["g2"], after["g2"]); // o manifesto tem nova data

        Assert.True((await _service.DeleteSlotAsync(2)).IsSuccess);
        Assert.Equal(["g1", "g3"], _github.Gists.Keys.Order());
        Assert.Equal(2, (await _service.CreateBackupAsync("novo", GistBackupKind.Collections)).Value!.SlotNumber);
    }

    [Fact]
    public async Task RestoreAppliesSettingsAfterSavingARollbackCopy()
    {
        var saved = (await _settings.LoadAsync()).Value!;
        await _settings.SaveAsync(saved with { ParallelOperations = 4 });
        await _service.CreateBackupAsync("cfg", GistBackupKind.Full);
        await _settings.SaveAsync(saved with { ParallelOperations = 9 });

        var restored = await _service.RestoreSlotAsync(1);

        Assert.True(restored.IsSuccess, restored.Message);
        Assert.NotNull(restored.Value!.PackagesJson);
        Assert.Equal(4, (await _settings.LoadAsync()).Value!.ParallelOperations);
        Assert.Contains("\"parallelOperations\": 9",
            File.ReadAllText(Path.Combine(_root, GitHubGistBackupService.RollbackFile)), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TamperedPayloadIsRejectedWithoutTouchingSettings()
    {
        await _service.CreateBackupAsync("cfg", GistBackupKind.Settings);
        var file = _github.Gists["g1"]["files"]![GitHubGistBackupService.PayloadFile]!;
        file["content"] = file["content"]!.GetValue<string>() + " ";

        var restored = await _service.RestoreSlotAsync(1);

        Assert.Equal(OperationErrorCode.HashMismatch, restored.ErrorCode);
        Assert.False(File.Exists(Path.Combine(_root, GitHubGistBackupService.RollbackFile)));
        Assert.False(File.Exists(Path.Combine(_root, "settings.json")));
    }

    [Fact]
    public async Task UnauthorizedInvalidatesTheSession()
    {
        _github.Unauthorized = true;

        Assert.False((await _service.ListSlotsAsync()).IsSuccess);

        Assert.Equal("token", _auth.Invalidated);
    }

    private sealed class FakeGitHub : HttpMessageHandler
    {
        private int _next;

        public Dictionary<string, JsonObject> Gists { get; } = [];
        public bool Unauthorized { get; set; }

        public Dictionary<string, string> Snapshot() => Gists.ToDictionary(g => g.Key, g => g.Value.ToJsonString());

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Unauthorized)
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);

            var id = request.RequestUri!.Segments.Length > 2 ? request.RequestUri.Segments[2] : null;
            if (request.Method == HttpMethod.Delete)
            {
                Gists.Remove(id!);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (request.Method != HttpMethod.Get)
            {
                var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject();
                if (id is null)
                {
                    id = $"g{++_next}";
                    body["id"] = id;
                    Gists[id] = body;
                }
                else
                {
                    Gists[id]["files"] = body["files"]!.DeepClone();
                }
            }

            return Json(id is null ? new JsonArray([.. Gists.Values.Select(gist => gist.DeepClone())]).ToJsonString()
                : Gists[id].ToJsonString());
        }

        private static HttpResponseMessage Json(string body) =>
            new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    private sealed class FakePackages : IBackupPackageSource
    {
        public Task<OperationResult<PackageBundle>> SnapshotPackagesAsync(CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok(new PackageBundle(
                [new BundleEntry(ProviderIds.WinGet, "Git.Git", "Git", "1.0", "winget")])));
    }

    private sealed class FakeAuth : IGitHubAuthService
    {
        public string? Invalidated { get; private set; }
        public bool IsConfigured => true;

        public Task<OperationResult<string>> GetTokenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok("token"));

        public Task InvalidateAsync(string token, CancellationToken cancellationToken = default)
        {
            Invalidated = token;
            return Task.CompletedTask;
        }

        public Task<OperationResult<GitHubAuthState>> GetStateAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OperationResult<GitHubDeviceCode>> BeginSignInAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OperationResult<GitHubUserProfile>> CompleteSignInAsync(GitHubDeviceCode code, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OperationResult<GitHubUserProfile>> GetProfileAsync(bool refresh = false, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<byte[]?> GetAvatarAsync(string url, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OperationResult> SignOutAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
