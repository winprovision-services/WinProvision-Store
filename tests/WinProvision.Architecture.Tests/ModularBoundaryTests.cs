using System.Xml.Linq;
using Xunit;

namespace WinProvision.Architecture.Tests;

public sealed class ModularBoundaryTests
{
    private static string SrcRoot => Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src"));

    [Fact]
    public void ContractsMustHaveZeroProjectReferences()
    {
        var csproj = Path.Combine(SrcRoot, "WinProvision.Contracts", "WinProvision.Contracts.csproj");
        var refs = GetProjectReferences(csproj);
        Assert.Empty(refs);
    }

    [Fact]
    public void CoreMayOnlyReferenceContracts()
    {
        var csproj = Path.Combine(SrcRoot, "WinProvision.Core", "WinProvision.Core.csproj");
        var refs = GetProjectReferences(csproj);
        Assert.All(refs, r => Assert.Equal("WinProvision.Contracts", Path.GetFileNameWithoutExtension(r)));
    }

    [Fact]
    public void EngineBaseMayOnlyReferenceContractsAndCore()
    {
        var csproj = Path.Combine(SrcRoot, "WinProvision.Engine.Base", "WinProvision.Engine.Base.csproj");
        if (!File.Exists(csproj))
            return;

        var refs = GetProjectReferences(csproj).Select(Path.GetFileNameWithoutExtension);
        Assert.All(refs, r => Assert.True(
            r is "WinProvision.Contracts" or "WinProvision.Core",
            $"WinProvision.Engine.Base cannot reference '{r}'."));
    }

    [Fact]
    public void ProviderSubmodulesMustNeverReferenceSiblingBusinessOrOtherProviderModules()
    {
        var providersDir = Path.Combine(SrcRoot, "Providers");
        if (!Directory.Exists(providersDir))
            return;

        foreach (var domainDir in Directory.GetDirectories(providersDir))
        {
            var domainName = Path.GetFileName(domainDir);
            var interopProject = $"{domainName}.Interop";
            var orchestratorProject = $"{domainName}.Orchestrator";

            foreach (var csproj in Directory.GetFiles(domainDir, "*.csproj", SearchOption.AllDirectories))
            {
                var projectName = Path.GetFileNameWithoutExtension(csproj);
                var isOrchestrator = projectName.Equals(orchestratorProject, StringComparison.OrdinalIgnoreCase);
                var isInterop = projectName.Equals(interopProject, StringComparison.OrdinalIgnoreCase);

                var refs = GetProjectReferences(csproj)
                    .Select(r => Path.GetFileNameWithoutExtension(r)!)
                    .ToList();

                foreach (var target in refs)
                {
                    if (target is "WinProvision.Contracts" or "WinProvision.Core" or "WinProvision.Engine.Base")
                        continue;

                    if (isOrchestrator)
                    {
                        Assert.StartsWith($"{domainName}.", target, StringComparison.OrdinalIgnoreCase);
                    }
                    else if (!isInterop && target.Equals(interopProject, StringComparison.OrdinalIgnoreCase))
                    {
                        // Specialist modules of the same domain may use their own domain's low-level Interop layer.
                        continue;
                    }
                    else
                    {
                        Assert.Fail(
                            $"Specialist module '{projectName}' violated isolation by referencing '{target}'.");
                    }
                }
            }
        }
    }

    [Fact]
    public void OrchestrationMayOnlyReferenceProviderOrchestratorsAndBaseLayers()
    {
        var csproj = Path.Combine(SrcRoot, "WinProvision.Orchestration", "WinProvision.Orchestration.csproj");
        if (!File.Exists(csproj))
            return;

        var refs = GetProjectReferences(csproj).Select(r => Path.GetFileNameWithoutExtension(r)!);
        Assert.All(refs, r => Assert.True(
            r is "WinProvision.Contracts" or "WinProvision.Core" or "WinProvision.Engine.Base"
                 || r.EndsWith(".Orchestrator", StringComparison.Ordinal),
            $"WinProvision.Orchestration cannot reference specialist module '{r}'."));
    }

    /// <summary>
    /// The Provisioning domain reaches packages only through <c>IProfilePackageApplier</c> (Contracts). It must never
    /// reference the WinGet, Chocolatey or Store domains, nor the orchestration layer that composes them.
    /// </summary>
    [Fact]
    public void ProvisioningDomainMustNotReferencePackageProviderDomains()
    {
        var provisioningDir = Path.Combine(SrcRoot, "Extensions", "Provisioning");
        if (!Directory.Exists(provisioningDir))
            return;

        foreach (var csproj in Directory.GetFiles(provisioningDir, "*.csproj", SearchOption.AllDirectories))
        {
            var refs = GetProjectReferences(csproj).Select(r => Path.GetFileNameWithoutExtension(r)!);
            Assert.DoesNotContain(refs, r =>
                r.StartsWith("WinGet.", StringComparison.Ordinal)
                || r.StartsWith("Chocolatey.", StringComparison.Ordinal)
                || r.StartsWith("MicrosoftStore.", StringComparison.Ordinal)
                || r == "WinProvision.Orchestration");
        }
    }

    [Fact]
    public void ProvidersMustNotReferenceCli()
    {
        var providersDir = Path.Combine(SrcRoot, "Providers");
        if (!Directory.Exists(providersDir))
            return;

        foreach (var csproj in Directory.GetFiles(providersDir, "*.csproj", SearchOption.AllDirectories))
        {
            var refs = GetProjectReferences(csproj).Select(r => Path.GetFileNameWithoutExtension(r)!);
            Assert.DoesNotContain(refs, r => r.Equals("WinProvision.Cli", StringComparison.OrdinalIgnoreCase)
                                             || r.Equals("WinProvision.Orchestration", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void CliMustNeverReferenceGuiOrWindowsAppSdk()
    {
        var cliCsproj = Path.Combine(SrcRoot, "WinProvision.Cli", "WinProvision.Cli.csproj");
        if (!File.Exists(cliCsproj))
            return;

        var doc = XDocument.Load(cliCsproj);
        var projectRefs = GetProjectReferences(cliCsproj);
        Assert.DoesNotContain(projectRefs, r => r.Contains("WinProvision.Gui", StringComparison.OrdinalIgnoreCase));

        var packageRefs = doc.Descendants("PackageReference")
            .Select(e => e.Attribute("Include")?.Value ?? string.Empty);
        Assert.DoesNotContain(packageRefs, p =>
            p.Contains("Avalonia", StringComparison.OrdinalIgnoreCase) ||
            p.Contains("WindowsAppSDK", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// BLOCO-31: <c>WinProvision.Gui</c> consome o motor apenas pela camada de orquestração. Nunca referencia
    /// provedores diretamente (<c>Providers/*</c>) nem a CLI, e não depende de pacotes do UniGetUI.
    /// </summary>
    [Fact]
    public void GuiMustOnlyReachEngineThroughOrchestration()
    {
        var guiCsproj = Path.Combine(SrcRoot, "WinProvision.Gui", "WinProvision.Gui.csproj");
        if (!File.Exists(guiCsproj))
            return;

        var refs = GetProjectReferences(guiCsproj);
        Assert.All(refs, r =>
        {
            Assert.DoesNotContain("Providers", r, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("WinProvision.Cli", r, StringComparison.OrdinalIgnoreCase);
        });
        Assert.Contains(refs, r => Path.GetFileNameWithoutExtension(r) == "WinProvision.Orchestration");

        var doc = XDocument.Load(guiCsproj);
        Assert.DoesNotContain(
            doc.Descendants("PackageReference").Select(e => e.Attribute("Include")?.Value ?? string.Empty),
            p => p.StartsWith("UniGetUI", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Each <c>src/Platform/&lt;Modulo&gt;</c> is an isolated specialist: it references only Contracts and Core, never a
    /// sibling Platform module. Only AutoUpdate and CloudBackup (BLOCO-24/25) may also reach the engine base and orchestration.
    /// </summary>
    [Fact]
    public void PlatformModulesMustOnlyReferenceContractsAndCore()
    {
        var platformDir = Path.Combine(SrcRoot, "Platform");
        if (!Directory.Exists(platformDir))
            return;

        var csprojs = Directory.GetFiles(platformDir, "*.csproj", SearchOption.AllDirectories);
        Assert.NotEmpty(csprojs);

        foreach (var csproj in csprojs)
        {
            var moduleName = Path.GetFileNameWithoutExtension(csproj);
            var refs = GetProjectReferences(csproj).Select(r => Path.GetFileNameWithoutExtension(r)!).ToList();
            var mayUseEngineLayers = moduleName is "Platform.AutoUpdate" or "Platform.CloudBackup";

            foreach (var target in refs)
            {
                Assert.False(target.StartsWith("Platform.", StringComparison.Ordinal),
                    $"Platform module '{moduleName}' violated isolation by referencing sibling module '{target}'.");

                if (target is "WinProvision.Contracts" or "WinProvision.Core")
                    continue;

                Assert.True(mayUseEngineLayers && target is "WinProvision.Engine.Base" or "WinProvision.Orchestration",
                    $"Platform module '{moduleName}' cannot reference '{target}'.");
            }
        }
    }

    /// <summary>Cada extensão é uma ilha: só conhece Contracts e Core.</summary>
    [Fact]
    public void ExtensionsMayOnlyReferenceContractsAndCore()
    {
        var projects = Directory.GetFiles(Path.Combine(SrcRoot, "Extensions"), "*.csproj", SearchOption.AllDirectories);
        Assert.NotEmpty(projects);

        foreach (var csproj in projects)
        {
            // O domínio Provisioning tem orquestrador próprio (regras em ProvisioningDomainMustNotReferencePackageProviderDomains).
            if (csproj.Contains(Path.Combine("Extensions", "Provisioning") + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                continue;

            var refs = GetProjectReferences(csproj).Select(Path.GetFileNameWithoutExtension);
            Assert.All(refs, r => Assert.True(
                r is "WinProvision.Contracts" or "WinProvision.Core"
                    // Biblioteca de terceiros sem dependências do WinProvision.
                    || (r == "Devolutions.AgentSkills" && csproj.EndsWith("Extensions.AgentSkills.csproj", StringComparison.Ordinal)),
                $"Extension '{Path.GetFileNameWithoutExtension(csproj)}' cannot reference '{r}'."));
        }
    }

    private static List<string> GetProjectReferences(string csprojPath)
    {
        var doc = XDocument.Load(csprojPath);
        return doc.Descendants("ProjectReference")
            .Select(e => e.Attribute("Include")?.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Cast<string>()
            .ToList();
    }
}
