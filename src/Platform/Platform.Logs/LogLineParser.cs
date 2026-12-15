using System.Globalization;
using WinProvision.Contracts.Diagnostics;

namespace WinProvision.Platform.Logs;

/// <summary>
/// Interpreta uma linha de <c>StructuredLogLine</c>: <c>{ISO-8601} [Nível] [módulo] mensagem</c>.
/// Linhas fora desse formato viram uma entrada sem data, severidade e módulo, com o texto integral.
/// </summary>
internal static class LogLineParser
{
    /// <summary>Limite de texto por linha, para que uma linha patológica não ocupe a memória.</summary>
    public const int MaxMessageLength = 4096;

    public static LogEntry Parse(string source, string line)
    {
        var space = line.IndexOf(' ', StringComparison.Ordinal);
        if (space > 0
            && DateTimeOffset.TryParse(line.AsSpan(0, space), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var timestamp))
        {
            var rest = line[(space + 1)..];
            if (TryTakeBracket(ref rest, out var levelText)
                && TryTakeBracket(ref rest, out var module)
                && TryParseSeverity(levelText, out var severity))
            {
                return new LogEntry(source, timestamp, severity, module, Truncate(rest));
            }
        }

        return new LogEntry(source, null, null, string.Empty, Truncate(line));
    }

    private static bool TryTakeBracket(ref string rest, out string content)
    {
        content = string.Empty;
        if (!rest.StartsWith('['))
            return false;

        var close = rest.IndexOf(']', StringComparison.Ordinal);
        if (close < 0)
            return false;

        content = rest[1..close];
        rest = rest[(close + 1)..].TrimStart(' ');
        return true;
    }

    private static bool TryParseSeverity(string text, out LogSeverity severity)
    {
        switch (text)
        {
            case "Debug": severity = LogSeverity.Debug; return true;
            case "Info": severity = LogSeverity.Info; return true;
            case "Warning": severity = LogSeverity.Warning; return true;
            case "Error": severity = LogSeverity.Error; return true;
            default: severity = LogSeverity.Info; return false;
        }
    }

    private static string Truncate(string text) =>
        text.Length <= MaxMessageLength ? text : text[..MaxMessageLength] + "…";
}
