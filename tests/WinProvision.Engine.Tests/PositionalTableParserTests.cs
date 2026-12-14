using WinProvision.Engine.Base.Parsing;
using Xunit;

namespace WinProvision.Engine.Tests;

public sealed class PositionalTableParserTests
{
    [Fact]
    public void LocalizedHeadersProduceTheSameCellsAsEnglish()
    {
        const string english = """
            Name            Id           Version
            ---------------------------------------
            Git             Git.Git      2.47.1
            """;
        const string portuguese = """
            Nome            Id           Versão
            ---------------------------------------
            Git             Git.Git      2.47.1
            """;

        var en = PositionalTableParser.Parse(english);
        var pt = PositionalTableParser.Parse(portuguese);

        Assert.Equal(["Name", "Id", "Version"], en.Headers);
        Assert.Equal(["Nome", "Id", "Versão"], pt.Headers);
        Assert.Equal(en.Rows[0], pt.Rows[0]);
        Assert.Equal(["Git", "Git.Git", "2.47.1"], pt.Rows[0]);
    }

    [Fact]
    public void EmptyMiddleCellIsKeptAsEmptyString()
    {
        const string output = """
            Name        Id          Available   Source
            ------------------------------------------
            Git         Git.Git                 winget
            """;

        var table = PositionalTableParser.Parse(output);

        Assert.Equal(["Git", "Git.Git", string.Empty, "winget"], table.Rows[0]);
    }

    [Fact]
    public void TextWithoutSeparatorYieldsNoTable()
    {
        var table = PositionalTableParser.Parse("No installed package found matching input criteria.");

        Assert.Empty(table.Headers);
        Assert.Empty(table.Rows);
    }

    [Fact]
    public void ProseFooterAfterTableIsNotReturnedAsRow()
    {
        const string output = """
            Name        Id          Version
            ---------------------------------
            Git         Git.Git     2.47.1

            2 upgrades available.
            """;

        var table = PositionalTableParser.Parse(output);

        Assert.Single(table.Rows);
        Assert.Equal(["Git", "Git.Git", "2.47.1"], table.Rows[0]);
    }
}
