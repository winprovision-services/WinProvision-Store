using WinProvision.Contracts.Diagnostics;
using WinProvision.Contracts.Download;
using WinProvision.Core.Download;
using WinProvision.Core.Process;

namespace WinProvision.Core.Diagnostics;

/// <summary>
/// Ponto único de composição dos logs: um arquivo por fonte, todos no mesmo formato. Os provedores não sabem que são
/// registrados; recebem o <see cref="IProcessRunner"/> ou <see cref="IDownloadService"/> já decorado.
/// </summary>
public sealed class LogHub
{
    /// <summary>Teto dos logs de gerenciadores e downloads (mais um arquivo rotacionado).</summary>
    public const long ManagerMaxBytes = 1024 * 1024;

    private readonly string _directory;

    private readonly long _maxBytes;
    private readonly int _backupCount;

    /// <param name="directory">Pasta dos logs.</param>
    /// <param name="maxBytes">Tamanho máximo escolhido nas preferências; gerenciadores e downloads não passam de <see cref="ManagerMaxBytes"/>.</param>
    /// <param name="backupCount">Arquivos rotacionados mantidos.</param>
    public LogHub(string directory, long maxBytes = BoundedFileLogger.DefaultMaxBytes,
        int backupCount = BoundedFileLogger.DefaultBackupCount)
    {
        _maxBytes = maxBytes;
        _backupCount = backupCount;
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = directory;
    }

    public AppendLogWriter For(string source) => new(
        Path.Combine(_directory, source + ".log"),
        source == LogSources.App ? _maxBytes : Math.Min(_maxBytes, ManagerMaxBytes),
        _backupCount);

    public IProcessRunner Manager(string source, IProcessRunner inner) => new LoggingProcessRunner(inner, For(source), source);

    public IDownloadService Downloads(IDownloadService inner) => new LoggingDownloadService(inner, For(LogSources.Download));
}
