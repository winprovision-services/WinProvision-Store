using System.Text.RegularExpressions;

namespace WinProvision.Engine.Base.Parsing;

/// <summary>A fixed-width table printed by a CLI: its header cells and its data rows, in column order.</summary>
public sealed record ParsedTable(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows)
{
    public static ParsedTable Empty { get; } = new([], []);
}

/// <summary>
/// Locale-independent parser for tables printed by CLI package managers. Columns are derived from the
/// spacing of the header line (cells are separated by two or more spaces), so localized header names
/// (e.g. "Versão", "Correspondência") parse exactly like the English ones. The table starts at the first
/// line that is a dashed separator and is preceded by a non-blank header line; blank lines after it are skipped.
/// Rows are sliced by the header offsets; the last cell receives the rest of the line.
/// </summary>
public static partial class PositionalTableParser
{
    public static ParsedTable Parse(string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        using var reader = new StringReader(output);
        return Parse(ReadLines(reader));
    }

    public static ParsedTable Parse(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        string? previous = null;
        List<string>? headers = null;
        int[]? starts = null;
        var rows = new List<IReadOnlyList<string>>();

        foreach (var line in lines)
        {
            if (starts is null)
            {
                if (previous is not null && IsSeparator(line))
                {
                    var matches = CellPattern().Matches(previous);
                    headers = matches.Select(m => m.Value).ToList();
                    starts = matches.Select(m => m.Index).ToArray();
                }

                previous = IsBlank(line) ? null : line;
                continue;
            }

            // Footers such as "2 upgrades available." are prose with single spaces: a data row always shows cell gaps.
            if (IsBlank(line) || !MultiCellPattern().IsMatch(line))
                continue;

            rows.Add(SliceRow(line, starts));
        }

        return starts is null || headers is null
            ? ParsedTable.Empty
            : new ParsedTable(headers, rows);
    }

    private static IEnumerable<string> ReadLines(TextReader reader)
    {
        string? line;
        while ((line = reader.ReadLine()) is not null)
            yield return line;
    }

    private static string[] SliceRow(string line, int[] starts)
    {
        var cells = new string[starts.Length];
        for (int i = 0; i < starts.Length; i++)
        {
            int start = starts[i];
            if (start >= line.Length)
            {
                cells[i] = string.Empty;
                continue;
            }

            int end = i + 1 < starts.Length ? Math.Min(starts[i + 1], line.Length) : line.Length;
            cells[i] = line.Substring(start, end - start).Trim();
        }

        return cells;
    }

    private static bool IsBlank(string line) => string.IsNullOrWhiteSpace(line);

    private static bool IsSeparator(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.Length < 3)
            return false;

        foreach (var ch in trimmed)
        {
            if (ch != '-')
                return false;
        }

        return true;
    }

    /// <summary>A cell is a run of words separated by single spaces; two or more spaces end the cell.</summary>
    [GeneratedRegex(@"\S+(?: \S+)*")]
    private static partial Regex CellPattern();

    /// <summary>Two non-blank text runs separated by two or more spaces: the visible shape of a table row.</summary>
    [GeneratedRegex(@"\S {2,}\S")]
    private static partial Regex MultiCellPattern();
}
