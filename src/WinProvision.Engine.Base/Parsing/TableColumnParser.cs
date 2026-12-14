namespace WinProvision.Engine.Base.Parsing;

/// <summary>A column of a fixed-width CLI table, identified by its header name and start offset.</summary>
public sealed record TableColumn(string Name, int Start);

/// <summary>
/// Streaming parser for fixed-width tables printed by CLI package managers (e.g. <c>winget list</c>).
/// Columns are located from the header line; rows are sliced by those offsets. Lines are consumed lazily,
/// so only the current row is materialized.
/// </summary>
public static class TableColumnParser
{
    /// <summary>
    /// Locates the expected column names inside a header line, in order. Returns <c>null</c> if any name is missing.
    /// </summary>
    public static IReadOnlyList<TableColumn>? ParseHeader(string headerLine, IReadOnlyList<string> expectedColumns)
    {
        ArgumentNullException.ThrowIfNull(headerLine);
        ArgumentNullException.ThrowIfNull(expectedColumns);

        var columns = new List<TableColumn>(expectedColumns.Count);
        int cursor = 0;
        foreach (var name in expectedColumns)
        {
            int index = headerLine.IndexOf(name, cursor, StringComparison.Ordinal);
            if (index < 0)
                return null;

            columns.Add(new TableColumn(name, index));
            cursor = index + name.Length;
        }

        return columns;
    }

    /// <summary>
    /// Slices one row by the column offsets. The last column receives the remainder of the line.
    /// Missing trailing text yields empty strings; every value is trimmed.
    /// </summary>
    public static string[] ParseRow(string line, IReadOnlyList<TableColumn> columns)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(columns);

        var values = new string[columns.Count];
        for (int i = 0; i < columns.Count; i++)
        {
            int start = columns[i].Start;
            if (start >= line.Length)
            {
                values[i] = string.Empty;
                continue;
            }

            int length = i + 1 < columns.Count
                ? Math.Min(columns[i + 1].Start, line.Length) - start
                : line.Length - start;

            values[i] = line.Substring(start, length).Trim();
        }

        return values;
    }

    /// <summary>
    /// Streams table rows from raw output lines. Skips everything before the header line that contains all
    /// <paramref name="expectedColumns"/>, then skips the dashed separator line, then yields non-blank rows.
    /// Returns nothing if the header is never found.
    /// </summary>
    public static IEnumerable<string[]> ReadRows(IEnumerable<string> lines, IReadOnlyList<string> expectedColumns)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(expectedColumns);

        IReadOnlyList<TableColumn>? columns = null;
        bool separatorSeen = false;

        foreach (var line in lines)
        {
            if (columns is null)
            {
                columns = ParseHeader(line, expectedColumns);
                if (columns is not null)
                    separatorSeen = false;
                continue;
            }

            if (!separatorSeen)
            {
                separatorSeen = true;
                if (IsSeparator(line))
                    continue;
            }

            if (string.IsNullOrWhiteSpace(line))
                continue;

            yield return ParseRow(line, columns);
        }
    }

    private static bool IsSeparator(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.Length == 0)
            return false;

        foreach (var ch in trimmed)
        {
            if (ch != '-')
                return false;
        }

        return true;
    }
}
