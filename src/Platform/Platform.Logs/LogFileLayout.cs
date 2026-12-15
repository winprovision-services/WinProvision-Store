using System.Globalization;
using WinProvision.Contracts.Diagnostics;

namespace WinProvision.Platform.Logs;

/// <summary>
/// Descobre os arquivos de uma fonte no formato de <c>BoundedFileLogger</c>: <c>fonte.log</c> (ativo) e
/// <c>fonte.log.N</c> (rotações). Não assume um número fixo de rotações, pois ele vem das configurações.
/// </summary>
internal static class LogFileLayout
{
    /// <summary>Caminhos da fonte do mais antigo para o mais recente (o arquivo ativo por último).</summary>
    public static List<string> SegmentsOf(string logDirectory, string source)
    {
        var segments = new List<string>();
        if (!Directory.Exists(logDirectory))
            return segments;

        var activeName = source + ".log";
        var rotatedPrefix = activeName + ".";
        var rotated = new List<(int Index, string Path)>();
        string? active = null;

        foreach (var file in Directory.EnumerateFiles(logDirectory, source + ".log*"))
        {
            var name = Path.GetFileName(file);
            if (string.Equals(name, activeName, StringComparison.Ordinal))
            {
                active = file;
            }
            else if (name.StartsWith(rotatedPrefix, StringComparison.Ordinal)
                     && int.TryParse(name.AsSpan(rotatedPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var index)
                     && index > 0)
            {
                rotated.Add((index, file));
            }
        }

        // Maior índice = mais antigo. Ordena do mais antigo para o mais recente.
        rotated.Sort(static (left, right) => right.Index.CompareTo(left.Index));
        segments.AddRange(rotated.Select(item => item.Path));

        if (active is not null)
            segments.Add(active);

        return segments;
    }
}
