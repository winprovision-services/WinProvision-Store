using System.Net;
using System.Text;
using WinProvision.Contracts.Auth;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Security;
using WinProvision.Platform.GitHubAuth;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class GitHubDeviceAuthTests : IDisposable
{
    private const string Token = "gho_secret_token_123";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wp-auth-" + Guid.NewGuid().ToString("N"));
    private readonly List<TimeSpan> _delays = [];

    private string SessionFile => Path.Combine(_root, "auth", "github-session.dat");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task SignInPollsThenSavesAnEncryptedSession()
    {
        var service = Build(Pending(), Ok($$"""{"access_token":"{{Token}}","scope":"read:user,gist"}"""), User());

        var code = await service.BeginSignInAsync();
        Assert.Equal("ABCD-1234", code.Value!.UserCode);
        var result = await service.CompleteSignInAsync(code.Value);

        Assert.True(result.IsSuccess);
        Assert.Equal("ana", result.Value!.Login);
        Assert.Equal(Token, (await service.GetTokenAsync()).Value);
        Assert.Equal(GitHubAuthState.SignedIn, (await service.GetStateAsync()).Value);
        Assert.DoesNotContain(Token, Encoding.UTF8.GetString(File.ReadAllBytes(SessionFile)), StringComparison.Ordinal);

        // Reinício do app: outra instância lê a mesma sessão, e sair a apaga.
        var restarted = new DpapiGitHubSessionStore(SessionFile, new DpapiDataProtector());
        var loaded = (await restarted.LoadAsync()).Value!;
        Assert.Equal(Token, loaded.AccessToken);
        Assert.DoesNotContain(Token, loaded.ToString(), StringComparison.Ordinal);
        Assert.True((await restarted.ClearAsync()).IsSuccess);
        Assert.Null((await restarted.LoadAsync()).Value);
    }

    [Fact]
    public async Task SlowDownIncreasesTheInterval()
    {
        var service = Build(Ok("""{"error":"slow_down"}"""), Ok($$"""{"access_token":"{{Token}}"}"""), User());

        var result = await service.CompleteSignInAsync((await service.BeginSignInAsync()).Value!);

        Assert.True(result.IsSuccess);
        Assert.Equal([TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)], _delays);
    }

    [Theory]
    [InlineData("expired_token", OperationErrorCode.Timeout)]
    [InlineData("access_denied", OperationErrorCode.Cancelled)]
    public async Task RefusedCodesEndTheSignIn(string error, OperationErrorCode expected)
    {
        var service = Build(Ok($$"""{"error":"{{error}}"}"""));

        var result = await service.CompleteSignInAsync((await service.BeginSignInAsync()).Value!);

        Assert.Equal(expected, result.ErrorCode);
        Assert.False(File.Exists(SessionFile));
    }

    [Fact]
    public async Task CancellationStopsThePolling()
    {
        using var cancel = new CancellationTokenSource();
        var service = Build([], delay: (_, token) =>
        {
            cancel.Cancel();
            token.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        });

        var result = await service.CompleteSignInAsync((await service.BeginSignInAsync()).Value!, cancel.Token);

        Assert.Equal(OperationStatus.Cancelled, result.Status);
    }

    [Fact]
    public async Task UnauthorizedClearsTheSavedSession()
    {
        var service = Build(Ok($$"""{"access_token":"{{Token}}"}"""), User(), new(HttpStatusCode.Unauthorized));
        await service.CompleteSignInAsync((await service.BeginSignInAsync()).Value!);

        var refreshed = await service.GetProfileAsync(refresh: true);

        Assert.False(refreshed.IsSuccess);
        Assert.DoesNotContain(Token, refreshed.Message!, StringComparison.Ordinal);
        Assert.Equal(GitHubAuthState.SignedOut, (await service.GetStateAsync()).Value);
    }

    [Fact]
    public async Task WithoutClientIdNothingIsSent()
    {
        var service = new GitHubDeviceAuthService(new HttpClient(new Queue([])),
            new DpapiGitHubSessionStore(SessionFile, new DpapiDataProtector()), clientId: "");

        Assert.False((await service.BeginSignInAsync()).IsSuccess);
    }

    private GitHubDeviceAuthService Build(params HttpResponseMessage[] afterCode) => Build(afterCode, delay: null);

    private GitHubDeviceAuthService Build(HttpResponseMessage[] afterCode, Func<TimeSpan, CancellationToken, Task>? delay)
    {
        var deviceCode = Ok("""
            {"device_code":"dev","user_code":"ABCD-1234","verification_uri":"https://github.com/login/device","expires_in":900,"interval":5}
            """);
        return new GitHubDeviceAuthService(
            new HttpClient(new Queue([deviceCode, .. afterCode])),
            new DpapiGitHubSessionStore(SessionFile, new DpapiDataProtector()),
            "public-client-id",
            delay ?? ((wait, _) =>
            {
                _delays.Add(wait);
                return Task.CompletedTask;
            }));
    }

    private static HttpResponseMessage Ok(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Pending() => Ok("""{"error":"authorization_pending"}""");

    private static HttpResponseMessage User() => Ok("""{"login":"ana","name":"Ana"}""");

    private sealed class Queue(HttpResponseMessage[] responses) : HttpMessageHandler
    {
        private int _next;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.DoesNotContain("client_secret", request.Content?.ReadAsStringAsync(cancellationToken).Result ?? "",
                StringComparison.Ordinal);
            return Task.FromResult(responses[_next++]);
        }
    }
}
