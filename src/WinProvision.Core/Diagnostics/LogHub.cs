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

    public LogHub(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = directory;
    }

    public AppendLogWriter For(string source) => new(
        Path.Combine(_directory, source + ".log"),
        source == LogSources.App ? BoundedFileLogger.DefaultMaxBytes : ManagerMaxBytes);

    public IProcessRunner Manager(string source, IProcessRunner inner) => new LoggingProcessRunner(inner, For(source), source);

    public IDownloadService Downloads(IDownloadService inner) => new LoggingDownloadService(inner, For(LogSources.Download));
}
