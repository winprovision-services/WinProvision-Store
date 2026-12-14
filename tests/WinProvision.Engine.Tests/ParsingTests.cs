using WinProvision.Engine.Base.Parsing;
using Xunit;

namespace WinProvision.Engine.Tests;

public sealed class ProgressLineCollapserTests
{
    private static readonly string[] SpinnerFrames = ["|", "/", "-", "\\"];

    private static List<string> Render(IEnumerable<(string Text, OutputLineKind Kind)> stream)
    {
        var collapser = new ProgressLineCollapser();
        var rendered = new List<string>();
        foreach (var (text, kind) in stream)
        {
            if (collapser.Next(kind) is LineFold.ReplaceLast && rendered.Count > 0)
                rendered[^1] = text;
            else
                rendered.Add(text);
        }

        return rendered;
    }

    [Fact]
    public void SpinnerFramesCollapseToTheLastFrame()
    {
        var spinner = SpinnerFrames
            .Select(f => ($"Installing {f}", OutputLineKind.Progress));

        var rendered = Render(spinner);

        Assert.Equal(["Installing \\"], rendered);
    }

    [Fact]
    public void ProgressSettlesIntoTheFollowingInformationLine()
    {
        var stream = new List<(string, OutputLineKind)>
        {
            ("Fetching download url...", OutputLineKind.Information),
            ("[=====     ] 50 MB/100 MB", OutputLineKind.Progress),
            ("[==========] 100 MB/100 MB", OutputLineKind.Progress),
            ("Saved to C:\\out.exe", OutputLineKind.Information),
        };

        Assert.Equal(
            ["Fetching download url...", "Saved to C:\\out.exe"],
            Render(stream));
    }

    [Fact]
    public void NonProgressLinesAlwaysAppend()
    {
        var stream = new[]
        {
            ("line 1", OutputLineKind.Information),
            ("line 2", OutputLineKind.Verbose),
            ("line 3", OutputLineKind.Error),
        };

        Assert.Equal(["line 1", "line 2", "line 3"], Render(stream));
    }

    [Fact]
    public void FirstLineNeverReplaces()
    {
        Assert.Equal(LineFold.Append, new ProgressLineCollapser().Next(OutputLineKind.Progress));
    }
}

public sealed class TableColumnParserTests
{
    private static readonly string[] Columns = ["Name", "Id", "Version", "Source"];

    private const string Header = "Name                 Id                    Version   Source";
    private const string Separator = "----------------------------------------------------------";

    [Fact]
    public void ParseHeaderLocatesEachColumnInOrder()
    {
        var columns = TableColumnParser.ParseHeader(Header, Columns);

        Assert.NotNull(columns);
        Assert.Equal([0, 21, 43, 53], columns.Select(c => c.Start));
    }

    [Fact]
    public void ParseHeaderReturnsNullWhenAColumnIsMissing()
    {
        Assert.Null(TableColumnParser.ParseHeader(Header, ["Name", "Publisher"]));
    }

    [Fact]
    public void ParseRowSlicesByOffsetsAndTrims()
    {
        var columns = TableColumnParser.ParseHeader(Header, Columns)!;
        const string row = "Git                  Git.Git               2.45.0    winget";

        Assert.Equal(["Git", "Git.Git", "2.45.0", "winget"], TableColumnParser.ParseRow(row, columns));
    }

    [Fact]
    public void ParseRowGivesEmptyValuesForShortLines()
    {
        var columns = TableColumnParser.ParseHeader(Header, Columns)!;

        Assert.Equal(["Git", "Git.Git", "", ""], TableColumnParser.ParseRow("Git                  Git.Git", columns));
    }

    [Fact]
    public void ReadRowsSkipsPreambleSeparatorAndBlankLines()
    {
        var lines = new[]
        {
            "Gerenciador de Pacotes Windows",
            "Versão 1.9",
            Header,
            Separator,
            "Git                  Git.Git               2.45.0    winget",
            "",
            "Node                 OpenJS.NodeJS         22.1.0    winget",
        };

        var rows = TableColumnParser.ReadRows(lines, Columns).ToList();

        Assert.Equal(2, rows.Count);
        Assert.Equal("Git.Git", rows[0][1]);
        Assert.Equal("OpenJS.NodeJS", rows[1][1]);
    }

    [Fact]
    public void ReadRowsReturnsNothingWhenHeaderIsAbsent()
    {
        Assert.Empty(TableColumnParser.ReadRows(["no table here", "still nothing"], Columns));
    }

    [Fact]
    public void ReadRowsStreamsLazily()
    {
        var pulled = 0;
        IEnumerable<string> Source()
        {
            yield return Header;
            yield return Separator;
            for (int i = 0; i < 1000; i++)
            {
                pulled++;
                yield return "Pkg                  Pkg.Id                1.0       winget";
            }
        }

        using var enumerator = TableColumnParser.ReadRows(Source(), Columns).GetEnumerator();
        Assert.True(enumerator.MoveNext());

        Assert.Equal(1, pulled);
    }
}
