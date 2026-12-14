// Parte derivada de UniGetUI.PackageEngine.Managers.MicrosoftStore/MicrosoftStoreOutput.cs (ParseBoxTable e helpers).
// Copyright (c) 2025 Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI/blob/main/LICENSE
// Adaptado: leitor genérico de tabelas desenhadas com caracteres de caixa (┌ ┬ ┐ ├ ┤ └ ┘ │ ─) com fusão de células quebradas em linhas.
using System.Text.RegularExpressions;

namespace WinProvision.Engine.Base.Parsing;

/// <summary>A box-drawn table: header cells and body rows, with wrapped continuation lines already merged into their rows.</summary>
public sealed record BoxTable(IReadOnlyList<string> Headers, IReadOnlyList<string[]> Rows);

/// <summary>
/// Reads tables drawn with box-drawing characters, as printed by <c>store.exe</c>. Cells that wrap onto
/// continuation lines are merged into the row they belong to. A continuation line is recognised because its
/// anchor columns are empty; the anchor selector decides which columns those are.
/// </summary>
public static partial class BoxDrawingTableParser
{
    private const char TopLeft = '┌';
    private const char TopJoin = '┬';
    private const char TopRight = '┐';
    private const char RowLeft = '├';
    private const char RowRight = '┤';
    private const char BottomLeft = '└';
    private const char BottomRight = '┘';
    private const char Vertical = '│';
    private const char Horizontal = '─';

    /// <summary>
    /// Parses the first box table in <paramref name="lines"/>. Returns null when no table with a header and a body is found.
    /// </summary>
    public static BoxTable? Parse(
        IEnumerable<string> lines,
        Func<IReadOnlyList<string>, int[]> anchorSelector,
        Func<IReadOnlyList<string>, int[]>? concatSelector = null)
    {
        bool inTable = false;
        bool inBody = false;
        string[]? headerCells = null;
        int[] anchorColumns = [];
        int[] concatColumns = [];
        int[] columnWidths = [];
        List<string[]> rows = [];
        string[]? currentRow = null;
        string[]? headerLastSegments = null;
        string[]? rowLastSegments = null;

        foreach (string rawLine in lines)
        {
            string line = StripAnsi(rawLine).Trim();
            if (line.Length == 0)
                continue;

            if (!inTable)
            {
                if (IsTopBorder(line))
                {
                    inTable = true;
                    columnWidths = ReadColumnWidths(line);
                }
                continue;
            }

            if (IsBottomBorder(line))
            {
                if (currentRow is not null)
                    rows.Add(currentRow);
                break;
            }

            if (IsRowSeparator(line))
            {
                if (!inBody)
                {
                    if (headerCells is null)
                        return null;

                    inBody = true;
                    anchorColumns = anchorSelector(headerCells);
                    concatColumns = concatSelector is not null ? concatSelector(headerCells) : [];
                }
                else if (currentRow is not null)
                {
                    rows.Add(currentRow);
                    currentRow = null;
                }
                continue;
            }

            if (!line.StartsWith(Vertical) || !line.EndsWith(Vertical))
                continue;

            string[] cells = SplitTableRow(line);
            if (cells.Length == 0)
                continue;

            if (!inBody)
            {
                if (headerCells is null)
                {
                    headerCells = cells;
                    headerLastSegments = (string[])cells.Clone();
                }
                else
                {
                    AppendRowCells(headerCells, headerLastSegments!, cells, columnWidths, null);
                }
                continue;
            }

            if (headerCells is null || cells.Length != headerCells.Length)
                continue;

            bool startsNewRow = currentRow is null || HasAnchorContent(cells, anchorColumns);
            if (startsNewRow)
            {
                if (currentRow is not null)
                    rows.Add(currentRow);
                currentRow = cells;
                rowLastSegments = (string[])cells.Clone();
            }
            else
            {
                AppendRowCells(currentRow!, rowLastSegments!, cells, columnWidths, concatColumns);
            }
        }

        if (headerCells is null || !inBody)
            return null;

        return new BoxTable(headerCells, rows);
    }

    /// <summary>Index of the first header matching one of <paramref name="names"/> (case-insensitive), or -1.</summary>
    public static int FindColumn(IReadOnlyList<string> headers, params string[] names)
    {
        foreach (string candidate in names)
        {
            for (int i = 0; i < headers.Count; i++)
            {
                if (NormalizeHeader(headers[i]).Equals(candidate, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
        }

        return -1;
    }

    /// <summary>Every header index whose name matches one of <paramref name="names"/>.</summary>
    public static int[] FindAnchorColumns(IReadOnlyList<string> headers, params string[] names)
    {
        List<int> indices = [];
        for (int i = 0; i < headers.Count; i++)
        {
            string normalized = NormalizeHeader(headers[i]);
            foreach (string candidate in names)
            {
                if (normalized.Equals(candidate, StringComparison.OrdinalIgnoreCase))
                {
                    indices.Add(i);
                    break;
                }
            }
        }

        return [.. indices];
    }

    /// <summary>Trimmed cell text, or an empty string when the index is out of range.</summary>
    public static string Cell(string[] row, int index) =>
        index >= 0 && index < row.Length ? row[index].Trim() : string.Empty;

    /// <summary>Removes ANSI colour and cursor escape sequences.</summary>
    public static string StripAnsi(string line) => AnsiEscapeRegex().Replace(line, string.Empty);

    private static bool IsTopBorder(string line) =>
        line.Length >= 3 && line[0] == TopLeft && line[^1] == TopRight;

    private static bool IsRowSeparator(string line) =>
        line.Length >= 3 && line[0] == RowLeft && line[^1] == RowRight;

    private static bool IsBottomBorder(string line) =>
        line.Length >= 3 && line[0] == BottomLeft && line[^1] == BottomRight;

    private static string[] SplitTableRow(string line)
    {
        string inner = line[1..^1];
        string[] parts = inner.Split(Vertical);
        for (int i = 0; i < parts.Length; i++)
            parts[i] = parts[i].Trim();
        return parts;
    }

    private static void AppendRowCells(
        string[] target,
        string[] lastSegments,
        string[] continuation,
        int[] columnWidths,
        int[]? concatColumns)
    {
        int count = Math.Min(target.Length, continuation.Length);
        for (int i = 0; i < count; i++)
        {
            if (continuation[i].Length == 0)
                continue;

            if (target[i].Length == 0)
            {
                target[i] = continuation[i];
            }
            else if ((concatColumns is not null && Array.IndexOf(concatColumns, i) >= 0)
                     || IsMidWordBreak(i < lastSegments.Length ? lastSegments[i] : string.Empty,
                                       continuation[i],
                                       i < columnWidths.Length ? columnWidths[i] : -1))
            {
                target[i] += continuation[i];
            }
            else
            {
                target[i] = $"{target[i]} {continuation[i]}";
            }

            if (i < lastSegments.Length)
                lastSegments[i] = continuation[i];
        }
    }

    /// <summary>
    /// Reads the text width of each column from a top border. Each cell is padded with one space on both sides,
    /// so a column's text width is its run of horizontal lines minus two.
    /// </summary>
    private static int[] ReadColumnWidths(string topBorder)
    {
        string[] runs = topBorder[1..^1].Split(TopJoin);
        int[] widths = new int[runs.Length];
        for (int i = 0; i < runs.Length; i++)
            widths[i] = Math.Max(0, runs[i].Length - 2);
        return widths;
    }

    /// <summary>
    /// The Store breaks a word wider than its column mid-word. Such a break is recognised by the previous line
    /// being a single token that fills the column. For alphabetic text, the break is assumed only when the
    /// continuation does not start with an upper-case letter, which is what a new word usually does.
    /// </summary>
    private static bool IsMidWordBreak(string previous, string continuation, int columnWidth)
    {
        if (columnWidth <= 0 || previous.Length == 0 || continuation.Length == 0)
            return false;

        foreach (char c in previous)
        {
            if (char.IsWhiteSpace(c))
                return false;
        }

        int width = DisplayWidth(previous);
        bool endsWide = IsWide(previous[^1]);
        if (width < columnWidth - (endsWide ? 1 : 0))
            return false;

        if (endsWide || IsWide(continuation[0]))
            return true;

        return !char.IsUpper(continuation[0]);
    }

    private static int DisplayWidth(string text)
    {
        int width = 0;
        foreach (char c in text)
        {
            if (char.IsLowSurrogate(c))
                continue;
            width += IsWide(c) || char.IsHighSurrogate(c) ? 2 : 1;
        }

        return width;
    }

    // East Asian Wide and Fullwidth ranges of the Basic Multilingual Plane (UAX #11).
    private static bool IsWide(char c) =>
        c is >= 'ᄀ' and <= 'ᅟ'
            or >= '⺀' and <= '〾'
            or >= 'ぁ' and <= '㏿'
            or >= '㐀' and <= '䶿'
            or >= '一' and <= '鿿'
            or >= 'ꀀ' and <= '꓏'
            or >= '가' and <= '힣'
            or >= '豈' and <= '﫿'
            or >= '︰' and <= '﹏'
            or >= '＀' and <= '｠'
            or >= '￠' and <= '￦';

    private static bool HasAnchorContent(string[] cells, int[] anchorColumns)
    {
        if (anchorColumns.Length == 0)
            return cells.Length > 0 && cells[0].Length > 0;

        foreach (int index in anchorColumns)
        {
            if (index >= 0 && index < cells.Length && cells[index].Length > 0)
                return true;
        }

        return false;
    }

    private static string NormalizeHeader(string header) =>
        string.Join(' ', header.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [GeneratedRegex("\x1B\\[[0-9;?]*[ -/]*[@-~]")]
    private static partial Regex AnsiEscapeRegex();
}
