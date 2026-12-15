using System.Globalization;
using System.Text;
using System.Text.Json;

namespace WinProvision.Platform.CloudBackup;

/// <summary>Informação de um snapshot local de segurança.</summary>
public sealed record SnapshotInfo(string Name, string Path, DateTimeOffset CreatedAt, long SizeBytes);

/// <summary>
/// Snapshots locais de segurança com rotação. Antes de qualquer restauração, o estado atual é gravado aqui; mantém
/// apenas os <see cref="MaxSnapshots"/> mais recentes para proteger o SSD.
/// </summary>
public sealed class LocalBackupManager(string snapshotDirectory)
{
    public const int MaxSnapshots = 5;
    public const string SnapshotPrefix = "snapshot-";
    private const string SnapshotSuffix = ".json";
    private const string TimestampFormat = "yyyyMMdd'T'HHmmssfff'Z'";

    /// <summary>Pasta onde os snapshots são guardados.</summary>
    public string Directory { get; } = snapshotDirectory;

    /// <summary>Grava o documento como novo snapshot e remove os mais antigos além de <see cref="MaxSnapshots"/>.</summary>
    public async Task<string> CreateSnapshotAsync(LocalBackupDocument document, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        System.IO.Directory.CreateDirectory(Directory);

        var name = SnapshotPrefix + now.UtcDateTime.ToString(TimestampFormat, CultureInfo.InvariantCulture) + SnapshotSuffix;
        var path = Path.Combine(Directory, name);
        await WriteAtomicAsync(path, document, cancellationToken).ConfigureAwait(false);

        foreach (var stale in List().Skip(MaxSnapshots))
            File.Delete(stale.Path);

        return path;
    }

    /// <summary>Snapshots existentes, do mais recente para o mais antigo.</summary>
    public IReadOnlyList<SnapshotInfo> List()
    {
        if (!System.IO.Directory.Exists(Directory))
            return [];

        return System.IO.Directory.EnumerateFiles(Directory, SnapshotPrefix + "*" + SnapshotSuffix)
            .Select(path => new FileInfo(path))
            .OrderByDescending(info => info.Name, StringComparer.Ordinal)
            .Select(info => new SnapshotInfo(info.Name, info.FullName, info.LastWriteTimeUtc, info.Length))
            .ToList();
    }

    /// <summary>Escrita atômica: arquivo temporário na mesma pasta e troca pelo destino.</summary>
    public static async Task WriteAtomicAsync(string path, LocalBackupDocument document, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            System.IO.Directory.CreateDirectory(directory);

        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(document, CloudBackupJsonContext.Default.LocalBackupDocument);
            await File.WriteAllBytesAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    /// <summary>Escrita atômica de texto simples (usada para os arquivos restaurados).</summary>
    public static async Task WriteTextAtomicAsync(string path, string content, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            System.IO.Directory.CreateDirectory(directory);

        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, Encoding.UTF8.GetBytes(content), cancellationToken).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }
}
