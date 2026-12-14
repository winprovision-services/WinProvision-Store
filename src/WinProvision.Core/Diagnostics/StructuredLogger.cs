namespace WinProvision.Core.Diagnostics;

public enum LogLevel
{
    Debug = 0,
    Info = 1,
    Warning = 2,
    Error = 3
}

/// <summary>
/// Shared structured logger so all modules emit uniform, traceable diagnostics.
/// </summary>
public interface IStructuredLogger
{
    void Log(LogLevel level, string module, string message, Exception? exception = null);
}

public sealed class FileStructuredLogger : IStructuredLogger, IDisposable
{
    private readonly StreamWriter _writer;
    private readonly Lock _gate = new();

    public FileStructuredLogger(string logFilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logFilePath);
        var directory = Path.GetDirectoryName(logFilePath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        var stream = new FileStream(logFilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        _writer = new StreamWriter(stream) { AutoFlush = true };
    }

    public void Log(LogLevel level, string module, string message, Exception? exception = null)
    {
        var timestamp = DateTimeOffset.UtcNow.ToString("O");
        var line = exception is null
            ? $"{timestamp} [{level}] [{module}] {message}"
            : $"{timestamp} [{level}] [{module}] {message} | {exception.GetType().Name}: {exception.Message}";

        lock (_gate)
        {
            _writer.WriteLine(line);
        }
    }

    public void Dispose() => _writer.Dispose();
}
