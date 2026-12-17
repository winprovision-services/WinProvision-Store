using System.Net;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;
using WinProvision.Core.Network;
using Xunit;

namespace WinProvision.Core.Tests;

/// <summary>BLOCO-135: proxy personalizado. O proxy é estado global do processo, então estes testes não rodam em paralelo.</summary>
[Collection("ProxyRuntime")]
public sealed class ProxyRuntimeTests : IDisposable
{
    private readonly string? _httpBefore = Environment.GetEnvironmentVariable("HTTP_PROXY");
    private readonly string? _httpsBefore = Environment.GetEnvironmentVariable("HTTPS_PROXY");

    public void Dispose()
    {
        ProxyRuntime.Apply(new ProxySettings(), null);
        Environment.SetEnvironmentVariable("HTTP_PROXY", _httpBefore);
        Environment.SetEnvironmentVariable("HTTPS_PROXY", _httpsBefore);
    }

    [Theory]
    [InlineData("http://proxy:8080", true)]
    [InlineData("https://proxy.example.com", true)]
    [InlineData("socks5://127.0.0.1:1080", true)]
    [InlineData("socks4://proxy:1080", true)]
    [InlineData("ftp://proxy", false)]
    [InlineData("proxy:8080", false)]
    [InlineData("http://user:senha@proxy:8080", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OnlySupportedSchemesWithoutEmbeddedCredentialsAreValid(string? value, bool valid) =>
        Assert.Equal(valid, ProxyRuntime.IsValidProxyUrl(value, out _));

    [Fact]
    public void EnabledProxyIsUsedByHttpClientAndChildProcesses()
    {
        ProxyRuntime.Apply(new ProxySettings { Enabled = true, Url = "http://proxy.test:8080", AuthEnabled = true, Username = "ana@corp" }, "p@ss:w/rd");

        Assert.Equal(new Uri("http://proxy.test:8080/"), HttpClient.DefaultProxy.GetProxy(new Uri("https://example.com/x")));
        var credential = Assert.IsType<NetworkCredential>(HttpClient.DefaultProxy.Credentials);
        Assert.Equal("ana@corp", credential.UserName);
        Assert.Equal("p@ss:w/rd", credential.Password);

        var expected = "http://ana%40corp:p%40ss%3Aw%2Frd@proxy.test:8080/";
        Assert.Equal(expected, Environment.GetEnvironmentVariable("HTTP_PROXY"));
        Assert.Equal(expected, Environment.GetEnvironmentVariable("HTTPS_PROXY"));
    }

    [Theory]
    [InlineData("http://localhost/x")]
    [InlineData("http://127.0.0.1:53317/api")]
    [InlineData("http://192.168.0.20:53317/api")]
    [InlineData("http://10.1.2.3/")]
    [InlineData("http://172.16.5.5/")]
    [InlineData("http://servidor/")]
    public void LocalNetworkNeverGoesThroughTheProxy(string url)
    {
        ProxyRuntime.Apply(new ProxySettings { Enabled = true, Url = "http://proxy.test:8080" }, null);

        var destination = new Uri(url);
        Assert.Null(HttpClient.DefaultProxy.GetProxy(destination));
        Assert.True(HttpClient.DefaultProxy.IsBypassed(destination));
    }

    [Fact]
    public void PublicAddressesNearPrivateRangesStillUseTheProxy()
    {
        ProxyRuntime.Apply(new ProxySettings { Enabled = true, Url = "http://proxy.test:8080" }, null);

        Assert.NotNull(HttpClient.DefaultProxy.GetProxy(new Uri("http://172.32.0.1/")));
        Assert.NotNull(HttpClient.DefaultProxy.GetProxy(new Uri("http://github.com/")));
    }

    [Fact]
    public void DisablingRestoresTheEnvironmentAndStopsProxying()
    {
        ProxyRuntime.Apply(new ProxySettings { Enabled = true, Url = "http://proxy.test:8080" }, null);
        ProxyRuntime.Apply(new ProxySettings { Enabled = false, Url = "http://proxy.test:8080" }, null);

        Assert.Equal(_httpBefore, Environment.GetEnvironmentVariable("HTTP_PROXY"));
        Assert.NotEqual(new Uri("http://proxy.test:8080/"), HttpClient.DefaultProxy.GetProxy(new Uri("https://example.com/")));
    }

    [Fact]
    public void AuthWithoutPasswordSendsNoCredentials()
    {
        ProxyRuntime.Apply(new ProxySettings { Enabled = true, Url = "http://proxy.test:8080", AuthEnabled = true, Username = "ana" }, null);

        Assert.Null(HttpClient.DefaultProxy.Credentials as NetworkCredential);
        Assert.Equal("http://proxy.test:8080/", Environment.GetEnvironmentVariable("HTTP_PROXY"));
    }

    [Fact]
    public void InvalidAddressLeavesTheProxyOff()
    {
        ProxyRuntime.Apply(new ProxySettings { Enabled = true, Url = "http://u:p@proxy" }, "x");

        Assert.Equal(_httpBefore, Environment.GetEnvironmentVariable("HTTP_PROXY"));
    }

    [Fact]
    public async Task ApplyAsyncReadsSettingsAndTheStoredPassword()
    {
        var settings = new FakeSettings(new AppSettings
        {
            Proxy = new ProxySettings { Enabled = true, Url = "http://proxy.test:8080", AuthEnabled = true, Username = "ana" },
        });
        var secrets = new FakeSecrets { Value = "segredo" };

        await ProxyRuntime.ApplyAsync(settings, secrets);

        Assert.Equal(ProxyRuntime.PasswordSecret, secrets.AskedFor);
        Assert.Equal("segredo", ((NetworkCredential)HttpClient.DefaultProxy.Credentials!).Password);
    }

    [Fact]
    public async Task ApplyAsyncDoesNotTouchTheVaultWhenAuthIsOff()
    {
        var settings = new FakeSettings(new AppSettings { Proxy = new ProxySettings { Enabled = true, Url = "http://proxy.test:8080" } });
        var secrets = new FakeSecrets { Value = "segredo" };

        await ProxyRuntime.ApplyAsync(settings, secrets);

        Assert.Null(secrets.AskedFor);
    }

    private sealed class FakeSettings(AppSettings value) : ISettingsStore
    {
        public Task<OperationResult<AppSettings>> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(OperationResults.Ok(value));

        public Task<OperationResult> SaveAsync(AppSettings settings, CancellationToken cancellationToken = default) => Task.FromResult(OperationResult.Ok());

        public Task<OperationResult> ExportAsync(string destinationPath, CancellationToken cancellationToken = default) => Task.FromResult(OperationResult.Ok());

        public Task<OperationResult<AppSettings>> ImportAsync(string sourcePath, CancellationToken cancellationToken = default) => Task.FromResult(OperationResults.Ok(value));
    }

    private sealed class FakeSecrets : ISecureSettingsStore
    {
        public string? Value { get; init; }

        public string? AskedFor { get; private set; }

        public Task<OperationResult<string?>> GetSecretAsync(string name, CancellationToken cancellationToken = default)
        {
            AskedFor = name;
            return Task.FromResult(OperationResults.Ok(Value));
        }

        public Task<OperationResult> SetSecretAsync(string name, string value, CancellationToken cancellationToken = default) => Task.FromResult(OperationResult.Ok());

        public Task<OperationResult> RemoveSecretAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult(OperationResult.Ok());
    }
}
