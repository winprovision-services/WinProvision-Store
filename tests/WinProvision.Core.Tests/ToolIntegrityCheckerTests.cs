using WinProvision.Contracts.Operations;
using WinProvision.Core.Tools;
using Xunit;

namespace WinProvision.Core.Tests;

/// <summary>BLOCO-133: verificação de integridade das ferramentas ao iniciar.</summary>
public sealed class ToolIntegrityCheckerTests
{
    private sealed class FakeLocator(Dictionary<string, OperationResult<ToolLocation>> results) : IToolLocator
    {
        public Task<OperationResult<ToolLocation>> ResolveAsync(string toolName, CancellationToken cancellationToken = default) =>
            Task.FromResult(results[toolName]);
    }

    [Fact]
    public async Task ClassifiesVerifiedMissingAndCorruptedTools()
    {
        var locator = new FakeLocator(new()
        {
            ["a"] = OperationResults.Ok(new ToolLocation("a", "1", "a.exe", "00")),
            ["b"] = OperationResults.Fail<ToolLocation>(OperationErrorCode.ProviderUnavailable, "Binário ausente: b.exe"),
            ["c"] = OperationResults.Fail<ToolLocation>(OperationErrorCode.HashMismatch, "SHA-256 divergente"),
        });

        var report = await ToolIntegrityChecker.CheckAsync(locator, ["a", "b", "c"]);

        Assert.False(report.Passed);
        Assert.Equal(["a"], report.Verified);
        Assert.False(report.Issues.Single(i => i.Tool == "b").Corrupted);
        Assert.True(report.Issues.Single(i => i.Tool == "c").Corrupted);
        Assert.Contains("Alterada: c", report.ToText(), StringComparison.Ordinal);
        Assert.Contains("Ausente: b", report.ToText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PassesWhenEveryExpectedToolResolves()
    {
        var locator = new FakeLocator(new() { ["a"] = OperationResults.Ok(new ToolLocation("a", "1", "a.exe", "00")) });
        Assert.True((await ToolIntegrityChecker.CheckAsync(locator, ["a"])).Passed);
    }

    [Fact]
    public void ExpectedToolsFollowThePinsOfTheArchitecture()
    {
        var x64 = ToolIntegrityChecker.ExpectedFor("win-x64", ToolPins.Official);
        var arm64 = ToolIntegrityChecker.ExpectedFor("win-arm64", ToolPins.Official);

        Assert.Equal(ToolCatalog.Required.Count, x64.Count);
        Assert.Equal(["pinget", "winget-interop"], arm64.Order());
        Assert.DoesNotContain("gsudo", arm64);
    }
}
