using System.Text.Json;
using WinProvision.Core.Services;
using WinProvision.Elevation;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class ApplicationElevationProfileTests
{
    public static IEnumerable<object[]> Cases()
    {
        using Stream stream = typeof(ApplicationElevationProfileTests).Assembly
            .GetManifestResourceStream("WinProvision.Core.Tests.ElevationPolicyCases.json")!;
        using JsonDocument fixture = JsonDocument.Parse(stream);
#if DEBUG
        const int expectedColumn = 2;
#else
        const int expectedColumn = 4;
#endif
        foreach (JsonElement row in fixture.RootElement.EnumerateArray())
            yield return [Enum.Parse<ElevationCategory>(row[0].GetString()!), row[1].GetString()!,
                row[expectedColumn].GetBoolean(), row[3].GetString()!];
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task AppliesVersionedPathRule(ElevationCategory category, string root, bool allowed, string reason)
    {
        string directory = ApplicationElevationProfile.ResolveRoot(root)!;
        var policy = new ElevationPathPolicy(_ => { }, ElevationPolicyMode.Enforce,
            new CanonicalPathResolver(), ApplicationElevationProfile.FindRule);
        var command = new ElevatedCommand(Path.Combine(directory, "fixture.exe"), [], category);
        ElevationPolicyResult result = await policy.EvaluateAsync(command, CancellationToken.None);
        Assert.Equal(allowed, result.Allowed);
        Assert.Equal(allowed ? reason : "outside-approved-roots", result.Reason);
        if (!allowed)
        {
            var rejectingRunner = new ElevationRunner(policy, new UnexpectedDispatch(), new UnexpectedDispatch());
            ElevationResult rejected = await rejectingRunner.RunAsync(command);
            Assert.Equal(ElevationStatus.Rejected, rejected.Status);
            Assert.Equal(1625, rejected.ExitCode);
            Assert.Equal("outside-approved-roots", rejected.Error);
        }

        var outside = new ElevatedCommand(Path.Combine(Path.GetPathRoot(directory)!, "external-elevation-fixture", "fixture.exe"),
            [], category);
        var runner = new ElevationRunner(policy, new UnexpectedDispatch(), new UnexpectedDispatch());
        ElevationResult block = await runner.RunAsync(outside);
        Assert.Equal(ElevationStatus.Rejected, block.Status);
        Assert.Equal(1625, block.ExitCode);
        Assert.Equal("outside-approved-roots", block.Error);
        Assert.Null(block.ChildProcessId);
        Assert.Null(block.ChildTokenElevation);
    }

    [Fact]
    public void AppRootTracksInstallationDirectoryAndReleaseRejectsUntrustedWriters()
    {
        Assert.Equal(AppContext.BaseDirectory, ApplicationElevationProfile.ResolveRoot("App"));
        Assert.False(ApplicationElevationProfile.IsReleaseRoot("App/../temp"));
        Assert.False(ApplicationElevationProfile.IsReleaseRoot("Temp/fixture"));
        Assert.False(ApplicationElevationProfile.IsReleaseRoot("LocalApplicationData/fixture"));
        if (!OperatingSystem.IsWindows()) return;

        var permissions = new System.Security.AccessControl.FileSecurity();
        permissions.SetSecurityDescriptorSddlForm("O:BAD:(A;;FA;;;BA)(A;;FR;;;BU)");
        const System.Security.AccessControl.FileSystemRights write = System.Security.AccessControl.FileSystemRights.WriteData;
        Assert.True(ReleaseElevationPaths.HasTrustedWriters(permissions, write));
        permissions.SetSecurityDescriptorSddlForm("O:BAD:(A;;FA;;;BA)(A;;FW;;;BU)");
        Assert.False(ReleaseElevationPaths.HasTrustedWriters(permissions, write));
    }

    private sealed class UnexpectedDispatch : IElevatedRunner
    {
        public Task<ElevationResult> RunAsync(ElevatedCommand command, IProgress<string>? progress, CancellationToken token)
            => throw new InvalidOperationException("A regra deve recusar o caminho antes do despacho.");
    }

    private sealed class CanonicalPathResolver : IExecutablePathResolver
    {
        public bool TryResolve(string executablePath, out string resolvedPath, out string reason)
        {
            resolvedPath = executablePath;
            reason = "resolved";
            return true;
        }

        public bool TryResolveDirectory(string directoryPath, out string resolvedPath)
        {
            resolvedPath = directoryPath;
            return true;
        }
    }
}
