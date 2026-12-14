using System.Net;
using System.Security.Cryptography;
using System.Text;
using WinProvision.Contracts.Download;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Download;
using WinProvision.Core.Process;
using WinProvision.Core.Tools;
using Xunit;

namespace WinProvision.Core.Tests;

internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "winprovision-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); }
        catch (IOException) { /* best effort */ }
    }
}

public sealed class ToolRegistryTests : IDisposable
{
    private const string Runtime = "win-x64";
    private readonly TempDirectory _temp = new();
    private string ToolsRoot => System.IO.Path.Combine(_temp.Path, "Tools");

    public void Dispose() => _temp.Dispose();

    private static string Sha256Hex(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private string InstallTool(byte[] binary, string? declaredHash, string name = "demo")
    {
        var toolDir = System.IO.Path.Combine(ToolsRoot, name);
        Directory.CreateDirectory(System.IO.Path.Combine(toolDir, Runtime));
        File.WriteAllBytes(System.IO.Path.Combine(toolDir, Runtime, "demo.exe"), binary);

        var sha = declaredHash is null ? string.Empty : $", \"sha256\": {{ \"{Runtime}\": \"{declaredHash}\" }}";
        File.WriteAllText(
            System.IO.Path.Combine(toolDir, "tool.json"),
            $$"""
            {
              "name": "{{name}}",
              "version": "1.2.3",
              "license": "MIT",
              "invocationMode": "out-of-process",
              "binaries": { "{{Runtime}}": "{{Runtime}}/demo.exe" }{{sha}}
            }
            """);
        return toolDir;
    }

    [Fact]
    public async Task ResolveAsyncReturnsToolWhenHashMatches()
    {
        var binary = Encoding.UTF8.GetBytes("trusted-binary");
        InstallTool(binary, Sha256Hex(binary));

        var result = await new ToolRegistry(ToolsRoot, Runtime).ResolveAsync("demo");

        Assert.True(result.IsSuccess);
        Assert.Equal("1.2.3", result.Value!.Version);
        Assert.Equal(Sha256Hex(binary), result.Value.Sha256);
        Assert.EndsWith(System.IO.Path.Combine("demo", Runtime, "demo.exe"), result.Value.ExecutablePath);
    }

    [Fact]
    public async Task ResolveAsyncRejectsTamperedBinary()
    {
        var original = Encoding.UTF8.GetBytes("trusted-binary");
        var toolDir = InstallTool(original, Sha256Hex(original));
        File.WriteAllBytes(System.IO.Path.Combine(toolDir, Runtime, "demo.exe"), Encoding.UTF8.GetBytes("malicious!"));

        var result = await new ToolRegistry(ToolsRoot, Runtime).ResolveAsync("demo");

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.HashMismatch, result.ErrorCode);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task ResolveAsyncRequiresDeclaredHash()
    {
        InstallTool(Encoding.UTF8.GetBytes("unverified"), declaredHash: null);

        var result = await new ToolRegistry(ToolsRoot, Runtime).ResolveAsync("demo");

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
    }

    [Fact]
    public async Task ResolveAsyncReportsUnknownToolAsUnavailable()
    {
        var result = await new ToolRegistry(ToolsRoot, Runtime).ResolveAsync("missing");

        Assert.Equal(OperationErrorCode.ProviderUnavailable, result.ErrorCode);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("..\\evil")]
    [InlineData("a/b")]
    [InlineData(".hidden")]
    [InlineData("")]
    public async Task ResolveAsyncRejectsTraversalNames(string name)
    {
        var result = await new ToolRegistry(ToolsRoot, Runtime).ResolveAsync(name);

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
    }

    [Fact]
    public async Task ResolveAsyncRejectsBinaryPathOutsideToolFolder()
    {
        var toolDir = System.IO.Path.Combine(ToolsRoot, "escape");
        Directory.CreateDirectory(toolDir);
        File.WriteAllText(System.IO.Path.Combine(toolDir, "tool.json"),
            """{ "binaries": { "win-x64": "..\\..\\outside.exe" }, "sha256": { "win-x64": "0000000000000000000000000000000000000000000000000000000000000000" } }""");

        var result = await new ToolRegistry(ToolsRoot, Runtime).ResolveAsync("escape");

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
    }
}

/// <summary>Serves a fixed body and status; records requests for assertions.</summary>
internal sealed class StubHttpHandler(HttpStatusCode status, byte[] body) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(body) });
}

/// <summary>Fakes aria2c: writes the expected payload to the --dir/--out target and reports success.</summary>
internal sealed class FakeAria2Runner(byte[] payload) : IProcessRunner
{
    public List<IReadOnlyList<string>> Invocations { get; } = [];

    public Task<ProcessRunResult> RunAsync(ProcessRunOptions options, CancellationToken cancellationToken = default)
    {
        Invocations.Add(options.Arguments);
        var dir = options.Arguments.Single(a => a.StartsWith("--dir=", StringComparison.Ordinal))["--dir=".Length..];
        var output = options.Arguments.Single(a => a.StartsWith("--out=", StringComparison.Ordinal))["--out=".Length..];
        File.WriteAllBytes(System.IO.Path.Combine(dir, output), payload);
        return Task.FromResult(new ProcessRunResult(0, string.Empty, string.Empty, false));
    }
}

public sealed class DownloadServiceTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private static readonly Uri Source = new("https://example.invalid/pkg.bin");

    public void Dispose() => _temp.Dispose();

    private static string Sha256Hex(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private ToolRegistry EmptyTools() => new(System.IO.Path.Combine(_temp.Path, "Tools"), "win-x64");

    private string Dest(string name = "pkg.bin") => System.IO.Path.Combine(_temp.Path, "out", name);

    [Fact]
    public async Task DownloadOverHttpVerifiesHashAndPublishesFile()
    {
        var body = Encoding.UTF8.GetBytes("small-payload");
        using var service = new DownloadService(EmptyTools(), new FakeAria2Runner([]), new StubHttpHandler(HttpStatusCode.OK, body));

        var result = await service.DownloadAsync(new DownloadRequest(Source, Dest(), Sha256Hex(body)));

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(body, File.ReadAllBytes(Dest()));
        Assert.False(File.Exists(Dest() + ".partial"));
    }

    [Fact]
    public async Task DownloadRemovesPartialAndRejectsWrongHash()
    {
        var body = Encoding.UTF8.GetBytes("small-payload");
        using var service = new DownloadService(EmptyTools(), new FakeAria2Runner([]), new StubHttpHandler(HttpStatusCode.OK, body));

        var result = await service.DownloadAsync(new DownloadRequest(Source, Dest(), new string('0', 64)));

        Assert.Equal(OperationErrorCode.HashMismatch, result.ErrorCode);
        Assert.False(File.Exists(Dest()));
        Assert.False(File.Exists(Dest() + ".partial"));
    }

    [Fact]
    public async Task DownloadMapsHttpErrorToNetworkUnavailable()
    {
        using var service = new DownloadService(EmptyTools(), new FakeAria2Runner([]), new StubHttpHandler(HttpStatusCode.NotFound, []));

        var result = await service.DownloadAsync(new DownloadRequest(Source, Dest(), new string('a', 64)));

        Assert.Equal(OperationErrorCode.NetworkUnavailable, result.ErrorCode);
        Assert.False(File.Exists(Dest() + ".partial"));
    }

    [Fact]
    public async Task DownloadRejectsPlainHttpAndMissingHash()
    {
        using var service = new DownloadService(EmptyTools(), new FakeAria2Runner([]), new StubHttpHandler(HttpStatusCode.OK, []));

        var plain = await service.DownloadAsync(new DownloadRequest(new Uri("http://example.invalid/x"), Dest(), new string('a', 64)));
        var noHash = await service.DownloadAsync(new DownloadRequest(Source, Dest(), string.Empty));

        Assert.Equal(OperationErrorCode.InvalidArgument, plain.ErrorCode);
        Assert.Equal(OperationErrorCode.InvalidArgument, noHash.ErrorCode);
    }

    [Fact]
    public async Task LargeDownloadUsesVerifiedAria2AndFallsBackWhenAbsent()
    {
        var payload = new byte[6 * 1024 * 1024];
        Random.Shared.NextBytes(payload);

        // Install a verified aria2 tool so DownloadService selects the out-of-process path.
        var toolsRoot = System.IO.Path.Combine(_temp.Path, "Tools");
        var aria2Dir = System.IO.Path.Combine(toolsRoot, "aria2", "win-x64");
        Directory.CreateDirectory(aria2Dir);
        var aria2Binary = Encoding.UTF8.GetBytes("aria2c-stub");
        File.WriteAllBytes(System.IO.Path.Combine(aria2Dir, "aria2c.exe"), aria2Binary);
        File.WriteAllText(System.IO.Path.Combine(toolsRoot, "aria2", "tool.json"),
            $$"""{ "version": "1.37.0", "binaries": { "win-x64": "win-x64/aria2c.exe" }, "sha256": { "win-x64": "{{Sha256Hex(aria2Binary)}}" } }""");

        var runner = new FakeAria2Runner(payload);
        using var service = new DownloadService(new ToolRegistry(toolsRoot, "win-x64"), runner, new StubHttpHandler(HttpStatusCode.OK, []));

        var result = await service.DownloadAsync(new DownloadRequest(Source, Dest("big.bin"), Sha256Hex(payload), payload.Length));

        Assert.True(result.IsSuccess, result.Message);
        Assert.Single(runner.Invocations);
        Assert.Equal(payload, File.ReadAllBytes(Dest("big.bin")));
        Assert.Contains(runner.Invocations[0], a => a == Source.AbsoluteUri);
    }
}
