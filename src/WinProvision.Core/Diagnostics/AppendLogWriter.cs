// Gravação e rotação portadas de UniGetUI.Core.Logging.Logger — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-52).
using System.Text;

namespace WinProvision.Core.Diagnostics;

/// <summary>
/// Log compartilhado entre processos (GUI, CLI, tarefas): abre, grava e fecha a cada bloco, sem manter o arquivo preso.
/// Ao atingir o teto o arquivo vira <c>.1</c>. Todo texto é sanitizado antes de ir para o disco. Falhas de E/S nunca
/// interrompem quem está registrando.
/// </summary>
public sealed class AppendLogWriter : IStructuredLogger
{
    private const int MaxLineChars = 4096;
    private const int Attempts = 3;

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly Lock _gate = new();

    public AppendLogWriter(string path, long maxBytes = BoundedFileLogger.DefaultMaxBytes,
        int backupCount = BoundedFileLogger.DefaultBackupCount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 1024L);
        LogFilePath = Path.GetFullPath(path);
        MaxBytes = maxBytes;
        ArgumentOutOfRangeException.ThrowIfNegative(backupCount);
        BackupCount = backupCount;
    }

    public string LogFilePath { get; }

    public long MaxBytes { get; }

    public int BackupCount { get; }

    public void Log(LogLevel level, string moduleName, string message, Exception? exception = null) =>
        Write([Format(level, moduleName, message, exception)]);

    /// <summary>Uma linha pronta no formato padrão, para montar blocos gravados de uma só vez.</summary>
    public static string Format(LogLevel level, string moduleName, string message, Exception? exception = null)
    {
        var text = LogSanitizer.Sanitize(message).ReplaceLineEndings(" ");
        if (text.Length > MaxLineChars)
            text = text[..MaxLineChars] + "…";

        if (exception is not null)
            text += $" | {exception.GetType().Name}: {LogSanitizer.Sanitize(exception.Message).ReplaceLineEndings(" ")}";

        return StructuredLogLine.Format(level, moduleName, text, null);
    }

    public void Write(IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
            return;

        lock (_gate)
        {
            for (var attempt = 1; attempt <= Attempts; attempt++)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(LogFilePath)!);
                    Rotate();
                    using var stream = new FileStream(LogFilePath, FileMode.Append, FileAccess.Write, FileShare.Read);
                    using var writer = new StreamWriter(stream, Utf8);
                    foreach (var line in lines)
                        writer.WriteLine(line);
                    return;
                }
                catch (IOException) when (attempt < Attempts)
                {
                    Thread.Sleep(20); // outro processo está gravando
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return;
                }
            }
        }
    }

    private void Rotate()
    {
        var file = new FileInfo(LogFilePath);
        if (!file.Exists || file.Length < MaxBytes)
            return;

        if (BackupCount == 0)
        {
            File.Delete(LogFilePath);
            return;
        }

        // .1 é o mais recente; o mais antigo é sobrescrito.
        for (var index = BackupCount - 1; index >= 1; index--)
        {
            if (File.Exists($"{LogFilePath}.{index}"))
                File.Move($"{LogFilePath}.{index}", $"{LogFilePath}.{index + 1}", overwrite: true);
        }

        File.Move(LogFilePath, LogFilePath + ".1", overwrite: true);
    }
}
