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
    public void Package_orchestration_references_only_contracts_and_kernel()
    {
        string project = Path.Combine(ModularRoot, "Orchestration.Packages", "WinProvision.Orchestration.Packages.csproj");
        string text = File.ReadAllText(project);
        string[] references = Regex.Matches(text, "<ProjectReference\\s+Include=\\\"([^\\\"]+)\\\"")
            .Select(match => Path.GetFileNameWithoutExtension(match.Groups[1].Value)).ToArray();
        Assert.Equal(2, references.Length);
        Assert.Contains("WinProvision.Packages.Contracts", references);
        Assert.Contains("WinProvision.Kernel", references);
    }

    [Fact]
    public void Package_orchestration_keeps_responsibilities_in_separate_areas()
    {
        foreach (string area in new[] { "Selection", "Privilege", "Fallback", "Execution", "Translation" })
            Assert.NotEmpty(SourceFiles(Path.Combine(ModularRoot, "Orchestration.Packages", area)));
    }

    [Fact]
    public void Orchestration_does_not_name_engines_hosts_or_concrete_modules()
    {
        foreach (string source in SourceFiles(Path.Combine(ModularRoot, "Orchestration.Packages")))
        {
            string text = File.ReadAllText(source);
            Assert.DoesNotContain("WinProvision.Modules.", text, StringComparison.Ordinal);
            Assert.DoesNotContain("WinProvision.Adapters.", text, StringComparison.Ordinal);
            Assert.DoesNotContain("WinProvision.Store", text, StringComparison.Ordinal);
            Assert.DoesNotContain("WinProvision.Elevation", text, StringComparison.Ordinal);
            Assert.DoesNotContain("WinGet", text, StringComparison.OrdinalIgnoreCase);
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
            .Concat(SourceFiles(Path.Combine(ModularRoot, "Orchestration.Packages")))
            .Concat(SourceFiles(Path.Combine(ModularRoot, "tests"))
                .Where(file => !file.Contains("Architecture.Tests", StringComparison.Ordinal)));
        Regex stringLiteral = new("\"(?:\\\\.|[^\"\\\\])*\"", RegexOptions.Compiled);
        Regex appIdentity = new("^[A-Za-z][A-Za-z0-9_-]*(?:\\.[A-Za-z][A-Za-z0-9_-]*){1,}$", RegexOptions.Compiled);
        Regex installedAppPath = new("^[A-Za-z]:[\\\\/](?:Program Files|Users|Windows)[\\\\/](?!synthetic(?:[\\\\/]|$))",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        string nativeSurface = Path.Combine(ModularRoot, "Modules", "WinGet.Com", "NativeSurface");
        HashSet<string> winRtTypeNames = new(StringComparer.Ordinal)
        {
            "Windows.Foundation.Collections.ValueSet",
            "Windows.Foundation.DateTime",
            "Windows.Foundation.PropertyType",
            "Windows.Foundation.Uri",
            "Windows.Security.Cryptography.Certificates.Certificate",
            "Windows.System.ProcessorArchitecture"
        };
        foreach (string file in files)
        foreach (Match match in stringLiteral.Matches(File.ReadAllText(file)))
        {
            string value = match.Value[1..^1];
            if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("packages.", StringComparison.Ordinal)
                || value.StartsWith("WinProvision.", StringComparison.Ordinal)
                || value.StartsWith("System.", StringComparison.Ordinal)
                || value.EndsWith(".synthetic", StringComparison.OrdinalIgnoreCase)
                || value.EndsWith(".synthetic.example", StringComparison.OrdinalIgnoreCase)
                || new[] { ".json", ".yaml", ".yml", ".cs", ".dll", ".exe", ".txt" }
                    .Any(extension => value.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
                continue;
            if (Path.GetDirectoryName(file) == nativeSurface && file.EndsWith(".g.cs", StringComparison.Ordinal)
                && winRtTypeNames.Contains(value))
                continue;
            Assert.False(appIdentity.IsMatch(value), $"App-like identity literal in {Path.GetRelativePath(Root, file)}: {value}");
            Assert.False(installedAppPath.IsMatch(value), $"App installation path literal in {Path.GetRelativePath(Root, file)}: {value}");
        }
    }

    [Fact]
    public void Every_data_theory_contains_assertions_and_has_a_test_body()
    {
        Regex theory = new(@"\[Theory\](?:(?!\[Fact\]|\[Theory\])[\s\S])*?^    public [^{]+\{\r?\n(?<body>[\s\S]*?)^    \}",
            RegexOptions.Compiled | RegexOptions.Multiline);
        int methods = 0;
        foreach (string file in SourceFiles(Path.Combine(ModularRoot, "tests"))
                     .Where(file => !file.Contains("Architecture.Tests", StringComparison.Ordinal)))
        {
            string text = File.ReadAllText(file);
            int declared = Regex.Matches(text, @"^\s*\[Theory\]", RegexOptions.Multiline).Count;
            MatchCollection bodies = theory.Matches(text);
            Assert.Equal(declared, bodies.Count);
            foreach (Match body in bodies)
            {
                methods++;
                Assert.Contains("Assert.", body.Groups["body"].Value, StringComparison.Ordinal);
            }
        }
        Assert.True(methods > 0, "The modular test suite must contain asserted data theories.");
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
