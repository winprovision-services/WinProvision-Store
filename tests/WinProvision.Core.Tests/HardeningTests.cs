using WinProvision.Contracts.Operations;
using WinProvision.Core.Process;
using WinProvision.Core.Security;
using WinProvision.Core.Tools;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class HardeningTests
{
    [Fact]
    public async Task OfficialPinsMatchTheRepositoryTools()
    {
        foreach (var (key, _) in ToolPins.Official)
        {
            var parts = key.Split('/');
            var result = await new ToolRegistry(RepositoryTools(), parts[1], ToolPins.Official).ResolveAsync(parts[0]);
            Assert.True(result.IsSuccess, $"{key}: {result.Message}");
        }
    }

    [Fact]
    public async Task ManifestHashThatDiffersFromThePinIsRefused()
    {
        var pins = new Dictionary<string, string> { ["gsudo/win-x64"] = new string('0', 64) };

        var result = await new ToolRegistry(RepositoryTools(), "win-x64", pins).ResolveAsync("gsudo");

        Assert.Equal(OperationErrorCode.HashMismatch, result.ErrorCode);
    }

    [Fact]
    public void ProcessOutputKeepsOnlyTheNewestLines()
    {
        var buffer = new BoundedTextBuffer(8);
        buffer.AppendLine("aaaa");
        buffer.AppendLine("bbbb");
        buffer.AppendLine("cccc");

        Assert.Equal($"bbbb{Environment.NewLine}cccc{Environment.NewLine}", buffer.ToString());
    }

    [Fact]
    public void UnsignedFileIsNotTrusted()
    {
        var path = Path.GetTempFileName();
        try
        {
            Assert.False(AuthenticodeVerifier.IsSignedBy(path, "Microsoft Corporation"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static string RepositoryTools()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "WinProvision.Next.slnx")))
            directory = directory.Parent;
        return Path.Combine(directory!.FullName, "Tools");
    }
}
