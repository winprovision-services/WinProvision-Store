using WinProvision.Contracts.Packages;
using WinProvision.Providers.WinGet.Catalog;
using WinProvision.Providers.WinGet.Installer;
using Xunit;

namespace WinProvision.Providers.Tests;

public sealed class WinGetShowDetailsTests
{
    private const string PortugueseShow = """
        Encontrado Git [Git.Git]
        Versão: 2.56.1.2
        Fornecedor: The Git Development Community
        Autor: Johannes
        Descrição:
          Git is a version control system.
          Second line.
        Página inicial: https://gitforwindows.org/
        Licença: GPL-2.0
        URL da licença: https://example.org/LICENSE
        Notas de Versão
          Changes since 2.56.1
          - Comes with Bash.
        URL de Notas de Versão: https://example.org/notes
        Documentação:
          Wiki: https://example.org/wiki
        Marcas:
          git
          vcs
        Instaladora:
          Tipo de instalador: inno
          URL do instalador: https://example.org/git.exe
          Instalador SHA256: abc123
          Data do Lançamento: 2026-11-30
          Dependências:
            - Dependências de Pacote:
                Microsoft.VCRedist.2015+.x64
        """;

    [Fact]
    public void ParseShow_ReadsBlocksInstallerTagsAndDependencies()
    {
        var details = WinGetCatalogParser.ParseShow(PortugueseShow, "Git.Git");

        Assert.NotNull(details);
        Assert.Equal("The Git Development Community", details.Publisher);
        Assert.Equal("Johannes", details.Author);
        Assert.Equal("Git is a version control system.\nSecond line.", details.Description);
        Assert.Equal("https://example.org/LICENSE", details.LicenseUrl);
        Assert.Equal("Changes since 2.56.1\n- Comes with Bash.", details.ReleaseNotes);
        Assert.Equal("https://example.org/notes", details.ReleaseNotesUrl);
        Assert.Equal(["git", "vcs"], details.Tags);
        Assert.Equal("inno", details.InstallerType);
        Assert.Equal("https://example.org/git.exe", details.InstallerUrl);
        Assert.Equal("abc123", details.InstallerSha256);
        Assert.Equal("2026-11-30", details.ReleaseDate);
        Assert.Equal(["Microsoft.VCRedist.2015+.x64"], details.Dependencies);
        Assert.Equal("https://github.com/microsoft/winget-pkgs/tree/master/manifests/g/Git/Git/2.56.1.2", details.ManifestUrl);
    }

    [Fact]
    public void BuildArguments_PassesIgnoreHashToWinGetAndKeepsTheRestAsCustom()
    {
        var arguments = WinGetInstaller.BuildArguments(
            WinGetInstallAction.Install,
            new PackageIdentity("winget", "Git.Git"),
            customArguments: "/LOG --ignore-security-hash");

        Assert.Contains("--ignore-security-hash", arguments);
        Assert.Equal("/LOG", arguments[arguments.ToList().IndexOf("--custom") + 1]);
    }
}
