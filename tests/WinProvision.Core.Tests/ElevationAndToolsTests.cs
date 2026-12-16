using WinProvision.Contracts.Operations;
using WinProvision.Core.Tools;
using Xunit;

namespace WinProvision.Core.Tests;

/// <summary>Checks the external tools shipped in the repository's <c>Tools/</c> folder against their manifests.</summary>
public sealed class RepositoryToolsTests
{
    private static string FindRepositoryTools()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "Tools");
            if (File.Exists(Path.Combine(candidate, "gsudo", "tool.json")))
                return candidate;
            directory = directory.Parent;
        }

        throw new InvalidOperationException("Pasta Tools/ do repositório não encontrada a partir do diretório de saída.");
    }

    [Fact]
    public async Task EveryRequiredToolResolvesWithItsDeclaredSha256()
    {
        var registry = new ToolRegistry(FindRepositoryTools(), "win-x64");

        foreach (var name in ToolCatalog.Required)
        {
            var result = await registry.ResolveAsync(name);

            Assert.True(result.IsSuccess, $"{name}: {result.Message}");
            Assert.Equal(64, result.Value!.Sha256.Length);
            Assert.True(File.Exists(result.Value.ExecutablePath), result.Value.ExecutablePath);
        }
    }

    [Fact]
    public void RequiredToolsAreTheFiveShippedUtilities()
    {
        Assert.Equal(["gsudo", "winget-interop", "aria2", "pinget", "7zip-extra"], ToolCatalog.Required);
    }
}
