using System.Text;

namespace WinProvision.Core.Diagnostics;

/// <summary>
/// File logger with a hard size budget to protect the SSD: when the active file would exceed
/// <see cref="MaxBytes"/>, it is rotated (<c>log</c> -> <c>log.1</c> -> ... up to <see cref="BackupCount"/>)
/// and the oldest backup is discarded. Defaults: 5 MB x 2 files (active + one backup).
/// </summary>
public sealed class BoundedFileLogger : IStructuredLogger, IDisposable
{
    public const long DefaultMaxBytes = 5L * 1024 * 1024;
    public const int DefaultBackupCount = 1;

    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly string _path;
    private readonly long _maxBytes;
    private readonly int _backupCount;
    private readonly Lock _gate = new();
    private FileStream _stream;
    private StreamWriter _writer;
    private long _size;
    private bool _disposed;

    public BoundedFileLogger(string logFilePath, long maxBytes = DefaultMaxBytes, int backupCount = DefaultBackupCount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logFilePath);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 1024L);
        ArgumentOutOfRangeException.ThrowIfNegative(backupCount);

        _path = Path.GetFullPath(logFilePath);
        _maxBytes = maxBytes;
        _backupCount = backupCount;

        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        (_stream, _writer) = Open();
        _size = _stream.Length;
    }

    public long MaxBytes => _maxBytes;

    public int BackupCount => _backupCount;

    public string LogFilePath => _path;

    public void Log(LogLevel level, string moduleName, string message, Exception? exception = null)
    {
        // Mesmo tratamento do log do aplicativo: segredos, caminhos e (se escolhido) o nome do usuário não vão ao disco.
        var line = AppendLogWriter.Format(level, moduleName, message, exception);
        var byteCount = Utf8.GetByteCount(line) + Utf8.GetByteCount(Environment.NewLine);

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_size > 0 && _size + byteCount > _maxBytes)
                Rotate();

            _writer.WriteLine(line);
            _size += byteCount;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            _writer.Dispose();
        }
    }

    private (FileStream Stream, StreamWriter Writer) Open()
    {
        var stream = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        var writer = new StreamWriter(stream, Utf8) { AutoFlush = true };
        return (stream, writer);
    }

    private void Rotate()
    {
        _writer.Dispose();

        try
        {
            if (_backupCount == 0)
            {
                File.Delete(_path);
            }
            else
            {
                // Shift log.(n-1) -> log.n, discarding the oldest backup.
                var oldest = BackupName(_backupCount);
                if (File.Exists(oldest))
                    File.Delete(oldest);

                for (var index = _backupCount - 1; index >= 1; index--)
                {
                    var source = BackupName(index);
                    if (File.Exists(source))
                        File.Move(source, BackupName(index + 1), overwrite: true);
                }

                File.Move(_path, BackupName(1), overwrite: true);
            }
        }
        catch (IOException)
        {
            // Another process may hold the file open; keep appending instead of losing diagnostics.
        }

        (_stream, _writer) = Open();
        _size = _stream.Length;
    }

    private string BackupName(int index) => $"{_path}.{index}";
}
