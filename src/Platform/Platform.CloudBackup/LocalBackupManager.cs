// Porte adaptado de UniGetUI (LocalBackupManager) — Copyright (c) 2025 Martí Climent — MIT License.
// Ver THIRD-PARTY-NOTICES.md.
using System.Globalization;
using System.Text;

namespace WinProvision.Platform.CloudBackup;

public sealed record LocalBackupInfo(string Name, string Path, DateTimeOffset CreatedAt, long SizeBytes);

/// <summary>Arquivos <c>.ubundle</c> do backup local: nome, data no nome e limite de cópias.</summary>
public static class LocalBackupManager
{
    public const string Extension = ".ubundle";
    private const string TimestampFormat = "yyyy-MM-dd HH-mm-ss";
    private const int MaxSequence = 100;

    public static string DefaultFileName() => $"{Environment.MachineName} pacotes instalados";

    /// <summary>
    /// Sem data, há um único arquivo, substituído a cada backup. Com data, cada backup cria um arquivo novo e nunca
    /// sobrescreve outro.
    /// </summary>
    public static async Task<string> SaveAsync(
        string directory, string fileName, bool timestamping, string contents, DateTime now, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(directory);
        var bytes = Encoding.UTF8.GetBytes(contents);
        if (!timestamping)
        {
            var path = Path.Combine(directory, fileName + Extension);
            var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                await File.WriteAllBytesAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
                File.Move(temporary, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }

            return path;
        }

        var stem = $"{fileName} {now.ToString(TimestampFormat, CultureInfo.InvariantCulture)}";
        for (var sequence = 1; sequence <= MaxSequence; sequence++)
        {
            var path = Path.Combine(directory, sequence == 1 ? stem + Extension : $"{stem} ({sequence}){Extension}");
            if (File.Exists(path))
                continue;

            await using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
            return path;
        }

        throw new IOException($"não há nome livre para o backup \"{stem}\" em {directory}.");
    }

    /// <summary>Apaga os mais antigos além de <paramref name="keep"/>. Só toca nos arquivos com o nome e a data esperados.</summary>
    public static int ApplyRetention(string directory, string fileName, int keep)
    {
        if (keep <= 0 || !Directory.Exists(directory))
            return 0;

        var deleted = 0;
        var old = Directory.EnumerateFiles(directory, "*" + Extension)
            .Select(path => (Path: path, Identity: Identity(Path.GetFileName(path), fileName)))
            .Where(backup => backup.Identity is not null)
            .OrderByDescending(backup => backup.Identity!.Value.Timestamp)
            .ThenByDescending(backup => backup.Identity!.Value.Sequence)
            .Skip(keep);
        foreach (var backup in old)
        {
            try
            {
                File.Delete(backup.Path);
                deleted++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // fica para a próxima limpeza
            }
        }

        return deleted;
    }

    public static IReadOnlyList<LocalBackupInfo> List(string directory) =>
        Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, "*" + Extension)
                .Select(path => new FileInfo(path))
                .OrderByDescending(info => info.LastWriteTimeUtc)
                .Select(info => new LocalBackupInfo(info.Name, info.FullName, info.LastWriteTimeUtc, info.Length))
                .ToList()
            : [];

    private static (DateTime Timestamp, int Sequence)? Identity(string name, string fileName)
    {
        var prefix = fileName + " ";
        if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
            return null;

        var value = name[prefix.Length..^Extension.Length];
        var sequence = 1;
        if (value.EndsWith(')'))
        {
            var separator = value.LastIndexOf(" (", StringComparison.Ordinal);
            if (separator < 0 || !int.TryParse(value[(separator + 2)..^1], NumberStyles.None, CultureInfo.InvariantCulture, out sequence))
                return null;

            value = value[..separator];
        }

        return DateTime.TryParseExact(value, TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var timestamp)
            ? (timestamp, sequence)
            : null;
    }
}
