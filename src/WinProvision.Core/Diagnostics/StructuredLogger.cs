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
    void Log(LogLevel level, string moduleName, string message, Exception? exception = null);
}

/// <summary>
/// Formats a single structured log line (shared by all file loggers).
/// </summary>
internal static class StructuredLogLine
{
    public static string Format(LogLevel level, string moduleName, string message, Exception? exception)
    {
        var timestamp = DateTimeOffset.UtcNow.ToString("O");
        return exception is null
            ? $"{timestamp} [{level}] [{moduleName}] {message}"
            : $"{timestamp} [{level}] [{moduleName}] {message} | {exception.GetType().Name}: {exception.Message}";
    }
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

    public void Log(LogLevel level, string moduleName, string message, Exception? exception = null)
    {
        var line = StructuredLogLine.Format(level, moduleName, message, exception);

        lock (_gate)
        {
            _writer.WriteLine(line);
        }
    }

    public void Dispose() => _writer.Dispose();
}
