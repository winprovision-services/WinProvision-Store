using System.Text.RegularExpressions;
using Xunit;

namespace WinProvision.Architecture.Tests;

public sealed class ModularBoundaryTests
{
    private static readonly string Root = FindRepositoryRoot();
    private static readonly string ModularRoot = Path.Combine(Root, "src", "WinProvision.WinGet.Modular");

    [Fact]
    public void Engine_modules_reference_only_their_contract_and_kernel()
    {
        foreach (string project in Directory.GetFiles(Path.Combine(ModularRoot, "Modules"), "*.csproj", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(project);
            string[] references = Regex.Matches(text, "<ProjectReference\\s+Include=\\\"([^\\\"]+)\\\"")
                .Select(match => Path.GetFileNameWithoutExtension(match.Groups[1].Value))
                .ToArray();
            Assert.All(references, reference => Assert.Contains(reference,
                new[] { "WinProvision.Packages.Contracts", "WinProvision.Kernel" }));
            Assert.Contains("WinProvision.Packages.Contracts", references);
        }
    }

    [Fact]
    public void Modules_do_not_own_process_or_host_concerns()
    {
        foreach (string source in SourceFiles(Path.Combine(ModularRoot, "Modules")))
        {
            string text = File.ReadAllText(source);
            Assert.DoesNotContain("ProcessStartInfo", text, StringComparison.Ordinal);
            Assert.DoesNotContain("System.Diagnostics.Process", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Elevator", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("WinProvision.Store", text, StringComparison.Ordinal);
            Assert.Contains("namespace WinProvision.Modules.WinGet.", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Modules_and_fixtures_contain_no_real_app_identity_literals()
    {
        IEnumerable<string> files = SourceFiles(Path.Combine(ModularRoot, "Modules"))
            .Concat(SourceFiles(Path.Combine(ModularRoot, "tests"))
                .Where(file => !file.Contains("Architecture.Tests", StringComparison.Ordinal)));
        Regex stringLiteral = new("\"(?:\\\\.|[^\"\\\\])*\"", RegexOptions.Compiled);
        Regex appIdentity = new("^[A-Z][A-Za-z0-9_-]*\\.[A-Z][A-Za-z0-9_-]*$", RegexOptions.Compiled);
        foreach (string file in files)
        foreach (Match match in stringLiteral.Matches(File.ReadAllText(file)))
        {
            string value = match.Value[1..^1];
            if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || value is "WinProvision.Kernel" or "WinProvision.Packages.Contracts"
                || value.EndsWith(".synthetic", StringComparison.OrdinalIgnoreCase)
                || value.EndsWith(".synthetic.example", StringComparison.OrdinalIgnoreCase))
                continue;
            Assert.False(appIdentity.IsMatch(value), $"App-like identity literal in {Path.GetRelativePath(Root, file)}: {value}");
        }
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "WinProvision.Store.slnx")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root was not found.");
    }

    private static IEnumerable<string> SourceFiles(string directory) =>
        Directory.GetFiles(directory, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(part => part is "bin" or "obj"));
}
