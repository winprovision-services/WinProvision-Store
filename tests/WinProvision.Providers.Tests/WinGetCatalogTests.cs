using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Core.Process;
using WinProvision.Providers.WinGet.Catalog;
using WinProvision.Providers.WinGet.Interop;
using Xunit;

namespace WinProvision.Providers.Tests;

/// <summary>Builds realistic fixed-width WinGet output so every fixture aligns the way the CLI prints it.</summary>
internal static class WinGetTableFixture
{
    public static string Row(int[] widths, params string[] cells)
    {
        var parts = new string[cells.Length];
        for (int i = 0; i < cells.Length; i++)
            parts[i] = i < cells.Length - 1 ? cells[i].PadRight(widths[i]) : cells[i];
        return string.Concat(parts);
    }

    public static string Separator(int length) => new('-', length);
}

public sealed class WinGetCatalogTests
{
    private static readonly int[] SearchWidths = [28, 30, 12, 16];
    private static readonly int[] SourceWidths = [10, 60];

    private static (WinGetCatalog Catalog, FakeProcessRunner Runner) Build(Func<ProcessRunOptions, ProcessRunResult> handler)
    {
        var runner = new FakeProcessRunner(handler);
        var files = new FakeWinGetFiles();
        files.ExistingFiles.Add(files.WinGetAlias);
        return (new WinGetCatalog(new WinGetClient(runner, new FakeToolLocator(), files)), runner);
    }

    private static ProcessRunResult Ok(string stdout) => new(0, stdout, string.Empty, false);

    private static ProcessRunResult Exit(int code) => new(code, string.Empty, string.Empty, false);

    private static string SearchTable(string[] header, params string[][] rows)
    {
        var lines = new List<string> { WinGetTableFixture.Row(SearchWidths, header), WinGetTableFixture.Separator(90) };
        lines.AddRange(rows.Select(r => WinGetTableFixture.Row(SearchWidths, r)));
        lines.Add(string.Empty);
        lines.Add("2 pacotes encontrados.");
        return string.Join('\n', lines);
    }

    [Fact]
    public async Task SearchParsesRowsAndIgnoresFooter()
    {
        var output = SearchTable(
            ["Name", "Id", "Version", "Match", "Source"],
            ["Git", "Git.Git", "2.47.1", "Tag: git", "winget"],
            ["Visual Studio Code", "Microsoft.VisualStudioCode", "1.96.0", "Moniker: code", "winget"]);
        var (catalog, runner) = Build(_ => Ok(output));

        var result = await catalog.SearchAsync("git", 5);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Count);
        Assert.Equal("Git", result.Value[0].Name);
        Assert.Equal("Git.Git", result.Value[0].Identity.PackageId);
        Assert.Equal("2.47.1", result.Value[0].Version);
        Assert.Equal("winget", result.Value[0].Identity.Source);
        Assert.Equal(["search", "git", "--count", "5", "--disable-interactivity"], runner.Calls[0].Arguments.ToArray());
    }

    [Fact]
    public async Task SearchWithPortugueseHeadersParsesTheSameAsEnglish()
    {
        var output = SearchTable(
            ["Nome", "Id", "Versão", "Correspondência", "Origem"],
            ["Git", "Git.Git", "2.47.1", "Tag: git", "winget"]);
        var (catalog, _) = Build(_ => Ok(output));

        var result = await catalog.SearchAsync("git");

        Assert.Single(result.Value!);
        Assert.Equal("Git.Git", result.Value![0].Identity.PackageId);
        Assert.Equal("2.47.1", result.Value[0].Version);
    }

    [Fact]
    public async Task SearchWithNoApplicationsIsAnEmptySuccess()
    {
        var (catalog, _) = Build(_ => Exit(unchecked((int)0x8A150014)));

        var result = await catalog.SearchAsync("nada-aqui");

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public void ParseSearchIgnoresCommandMonikerAndTagDetailLines()
    {
        var output = SearchTable(
            ["Name", "Id", "Version", "Match", "Source"],
            ["Git", "Git.Git", "2.47.1", "Tag: git", "winget"],
            ["Command: git", "Moniker: git", "Tag: git", string.Empty, string.Empty],
            ["Tag: git", "Tag: git", "Command: git", string.Empty, string.Empty]);

        var results = WinGetCatalogParser.ParseSearch(output);

        var single = Assert.Single(results);
        Assert.Equal("Git.Git", single.Identity.PackageId);
        Assert.Equal("winget", single.Identity.Source);
        Assert.DoesNotContain(results, r => r.Identity.PackageId.Contains(':') || r.Name.Contains(':'));
        Assert.DoesNotContain(results, r => r.Identity.Source is not null && r.Identity.Source.Contains(':'));
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("-x")]
    public async Task SearchRejectsEmptyOrOptionLikeQueriesWithoutRunningWinGet(string query)
    {
        var (catalog, runner) = Build(_ => Ok(string.Empty));

        var result = await catalog.SearchAsync(query);

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task ShowParsesEnglishFields()
    {
        const string output = """
            Found Git [Git.Git]
            Version: 2.47.1
            Publisher: The Git Development Community
            Description: Distributed version control system.
            Homepage: https://git-scm.com
            License: GPL-2.0-only
            """;
        var (catalog, _) = Build(_ => Ok(output));

        var result = await catalog.ShowAsync("Git.Git");

        Assert.True(result.IsSuccess);
        Assert.Equal("Git", result.Value!.Name);
        Assert.Equal("Git.Git", result.Value.Identity.PackageId);
        Assert.Equal("2.47.1", result.Value.Version);
        Assert.Equal("The Git Development Community", result.Value.Publisher);
        Assert.Equal("https://git-scm.com", result.Value.Homepage);
        Assert.Equal("GPL-2.0-only", result.Value.License);
    }

    [Fact]
    public async Task ShowWithVersionPassesVersionAndReadsInstallerUrl()
    {
        const string output = """
            Found Git [Git.Git]
            Version: 2.40.0
            Installer:
              Installer Url: https://github.com/git/Git-2.40.0-64-bit.exe
            """;
        var (catalog, runner) = Build(_ => Ok(output));

        var result = await catalog.ShowAsync("Git.Git", "2.40.0");

        Assert.Equal(["show", "--id", "Git.Git", "--exact", "--version", "2.40.0", "--disable-interactivity"], runner.Calls[0].Arguments.ToArray());
        Assert.Equal("https://github.com/git/Git-2.40.0-64-bit.exe", result.Value!.InstallerUrl);
    }

    [Fact]
    public async Task ShowRejectsVersionThatLooksLikeAnOption()
    {
        var (catalog, runner) = Build(_ => Ok("x"));

        var result = await catalog.ShowAsync("Git.Git", "--source");

        Assert.False(result.IsSuccess);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task ShowParsesPortugueseFields()
    {
        const string output = """
            Encontrado Git [Git.Git]
            Versão: 2.47.1
            Editor: The Git Development Community
            Licença: GPL-2.0-only
            """;
        var (catalog, _) = Build(_ => Ok(output));

        var result = await catalog.ShowAsync("Git.Git");

        Assert.Equal("2.47.1", result.Value!.Version);
        Assert.Equal("The Git Development Community", result.Value.Publisher);
        Assert.Equal("GPL-2.0-only", result.Value.License);
    }

    [Fact]
    public async Task ShowMapsNoManifestToPackageNotFound()
    {
        var (catalog, _) = Build(_ => Exit(unchecked((int)0x8A150017)));

        var result = await catalog.ShowAsync("Nao.Existe");

        Assert.Equal(OperationErrorCode.PackageNotFound, result.ErrorCode);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task ListVersionsReadsLinesBelowTheSeparator()
    {
        const string output = """
            Found Git [Git.Git]
            Version
            -------
            2.47.1
            2.46.0
            2.46.0

            """;
        var (catalog, runner) = Build(_ => Ok(output));

        var result = await catalog.ListVersionsAsync("Git.Git");

        Assert.Equal(["2.47.1", "2.46.0"], result.Value!.ToArray());
        Assert.Contains("--versions", runner.Calls[0].Arguments);
    }

    [Fact]
    public async Task ListSourcesParsesNameAndArgument()
    {
        var output = string.Join('\n',
            WinGetTableFixture.Row(SourceWidths, "Name", "Argument"),
            WinGetTableFixture.Separator(40),
            WinGetTableFixture.Row(SourceWidths, "winget", "https://cdn.winget.microsoft.com/cache"),
            WinGetTableFixture.Row(SourceWidths, "msstore", "https://storeedgefd.dsx.mp.microsoft.com/v9.0"));
        var (catalog, _) = Build(_ => Ok(output));

        var result = await catalog.ListSourcesAsync();

        Assert.Equal(2, result.Value!.Count);
        Assert.Equal("winget", result.Value[0].Name);
        Assert.Equal("https://cdn.winget.microsoft.com/cache", result.Value[0].Url);
        Assert.Equal("msstore", result.Value[1].Name);
    }

    [Fact]
    public async Task AddSourcePassesArgumentsAndReportsNonZeroExit()
    {
        var (catalog, runner) = Build(_ => Exit(1));

        var result = await catalog.AddSourceAsync("contoso", "https://example.test/feed", "Microsoft.PreIndexed.Package");

        Assert.Equal(OperationStatus.Failed, result.Status);
        Assert.Equal(OperationErrorCode.ProcessNonZeroExit, result.ErrorCode);
        Assert.Equal(1, result.NativeExitCode);
        Assert.Equal(
            ["source", "add", "--name", "contoso", "--arg", "https://example.test/feed", "--type", "Microsoft.PreIndexed.Package", "--accept-source-agreements", "--disable-interactivity"],
            runner.Calls[0].Arguments.ToArray());
    }

    [Fact]
    public async Task RemoveSourceRejectsOptionLikeNameWithoutRunningWinGet()
    {
        var (catalog, runner) = Build(_ => Ok(string.Empty));

        var result = await catalog.RemoveSourceAsync("--evil");

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task ResetSourcesSucceedsOnZeroExit()
    {
        var (catalog, runner) = Build(_ => Ok(string.Empty));

        var result = await catalog.ResetSourcesAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(["source", "reset", "--force", "--disable-interactivity"], runner.Calls[0].Arguments.ToArray());
    }
}
