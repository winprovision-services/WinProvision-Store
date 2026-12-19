using System.Net;
using WinProvision.Contracts.Auth;
using WinProvision.Contracts.Operations;
using WinProvision.Extensions.GitRepositories.Services;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class GitHubRepoProviderTests
{
    private const string Token = "token-de-teste";

    [Fact]
    public async Task LeAContaEOsRepositoriosComCacheERefresh()
    {
        var handler = new Handler(path => (HttpStatusCode.OK, path == "/user"
            ? """{"login":"ana"}"""
            : """[{"full_name":"ana/app","clone_url":"https://github.com/ana/app.git","private":true,"language":"C#","updated_at":"2026-01-02T03:04:05Z"}]"""));
        var provider = new GitHubRepoProvider(new HttpClient(handler), new Auth(Token));

        var first = await provider.ListAsync();
        await provider.ListAsync();

        Assert.True(first.IsSuccess, first.Message);
        Assert.Equal("ana", first.Value!.Login);
        var repo = Assert.Single(first.Value.Repositories);
        Assert.Equal(("ana/app", true, "C#"), (repo.FullName, repo.IsPrivate, repo.Language));
        Assert.Equal(2, handler.Calls);
        await provider.ListAsync(refresh: true);
        Assert.Equal(4, handler.Calls);
    }

    [Fact]
    public async Task SemLoginNaoChamaARedeEErroNaoVazaOToken()
    {
        var handler = new Handler(_ => (HttpStatusCode.Unauthorized, Token));

        var missing = await new GitHubRepoProvider(new HttpClient(handler), new Auth(null)).ListAsync();
        Assert.Equal((OperationErrorCode.InvalidArgument, 0), (missing.ErrorCode, handler.Calls));

        var expired = await new GitHubRepoProvider(new HttpClient(handler), new Auth(Token)).ListAsync();
        Assert.False(expired.IsSuccess);
        Assert.DoesNotContain(Token, expired.Message);
    }

    private sealed class Handler(Func<string, (HttpStatusCode, string)> answer) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Assert.Equal(Token, request.Headers.Authorization?.Parameter);
            var (status, body) = answer(request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }

    private sealed class Auth(string? token) : IGitHubAuthService
    {
        public bool IsConfigured => true;

        public Task<OperationResult<string>> GetTokenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(token is null
                ? OperationResults.Fail<string>(OperationErrorCode.InvalidArgument, "entre com o GitHub.")
                : OperationResults.Ok(token));

        public Task InvalidateAsync(string token, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<OperationResult<GitHubAuthState>> GetStateAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OperationResult<GitHubDeviceCode>> BeginSignInAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OperationResult<GitHubUserProfile>> CompleteSignInAsync(GitHubDeviceCode code, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OperationResult<GitHubUserProfile>> GetProfileAsync(bool refresh = false, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<byte[]?> GetAvatarAsync(string url, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OperationResult> SignOutAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
