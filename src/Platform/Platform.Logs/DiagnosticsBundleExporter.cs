using System.IO.Compression;
using System.Text;
using WinProvision.Contracts.Diagnostics;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Diagnostics;

namespace WinProvision.Platform.Logs;

/// <summary>
/// Gera o <c>.zip</c> de suporte: <c>info.txt</c>, <c>doctor.json</c>, <c>logs/*</c> (sanitizados, linha a linha) e
/// <c>tools/manifest.txt</c> (caminho relativo e tamanho de cada arquivo de <c>Tools/</c>, sem conteúdo binário).
/// O arquivo é montado em um temporário e movido ao final, para nunca deixar um <c>.zip</c> pela metade.
/// </summary>
public sealed class DiagnosticsBundleExporter(string logDirectory, string toolsRoot) : IDiagnosticsExporter
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly string _logDirectory = Path.GetFullPath(
        string.IsNullOrWhiteSpace(logDirectory) ? throw new ArgumentException("Pasta de logs obrigatória.", nameof(logDirectory)) : logDirectory);

    private readonly string _toolsRoot = Path.GetFullPath(
        string.IsNullOrWhiteSpace(toolsRoot) ? throw new ArgumentException("Pasta Tools obrigatória.", nameof(toolsRoot)) : toolsRoot);

    public async Task<OperationResult<DiagnosticsBundleSummary>> ExportAsync(
        string destinationZipPath,
        Func<CancellationToken, Task<string>> doctorReport,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationZipPath);
        ArgumentNullException.ThrowIfNull(doctorReport);

        var destination = Path.GetFullPath(destinationZipPath);
        if (!string.Equals(Path.GetExtension(destination), ".zip", StringComparison.OrdinalIgnoreCase))
            return OperationResults.Fail<DiagnosticsBundleSummary>(OperationErrorCode.InvalidArgument,
                "o pacote de diagnóstico deve ter a extensão .zip.");

        var temporary = destination + ".tmp";
        try
        {
            var directory = Path.GetDirectoryName(destination);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            int logFiles;
            int toolFiles;
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                await WriteTextEntryAsync(zip, "info.txt", InfoText(), cancellationToken);

                var doctor = await doctorReport(cancellationToken);
                await WriteTextEntryAsync(zip, "doctor.json", LogSanitizer.Sanitize(doctor), cancellationToken);

                logFiles = 0;
                foreach (var source in LogSources.Known)
                {
                    foreach (var path in LogFileLayout.SegmentsOf(_logDirectory, source))
                    {
                        await WriteSanitizedFileAsync(zip, "logs/" + Path.GetFileName(path), path, cancellationToken);
                        logFiles++;
                    }
                }

                toolFiles = await WriteToolsManifestAsync(zip, cancellationToken);
            }

            File.Move(temporary, destination, overwrite: true);
            return OperationResults.Ok(new DiagnosticsBundleSummary(destination, logFiles, toolFiles),
                $"pacote de diagnóstico gerado em {destination}.");
        }
        catch (UnauthorizedAccessException)
        {
            DeleteQuietly(temporary);
            return OperationResults.Fail<DiagnosticsBundleSummary>(OperationErrorCode.ElevationRequired,
                "acesso negado ao gerar o pacote de diagnóstico. Execute como administrador.");
        }
        catch (IOException ex)
        {
            DeleteQuietly(temporary);
            return OperationResults.Fail<DiagnosticsBundleSummary>(OperationErrorCode.Unknown,
                $"falha ao gerar o pacote de diagnóstico: {ex.Message}");
        }
        catch (OperationCanceledException)
        {
            DeleteQuietly(temporary);
            throw;
        }
    }

    private async Task<int> WriteToolsManifestAsync(ZipArchive zip, CancellationToken cancellationToken)
    {
        var manifest = new StringBuilder();
        var count = 0;
        if (!Directory.Exists(_toolsRoot))
        {
            manifest.AppendLine("pasta Tools/ ausente.");
        }
        else
        {
            foreach (var file in Directory.EnumerateFiles(_toolsRoot, "*", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();
                manifest.Append(Path.GetRelativePath(_toolsRoot, file))
                    .Append('\t')
                    .Append(new FileInfo(file).Length)
                    .AppendLine(" bytes");
                count++;
            }
        }

        await WriteTextEntryAsync(zip, "tools/manifest.txt", manifest.ToString(), cancellationToken);
        return count;
    }

    private static async Task WriteSanitizedFileAsync(ZipArchive zip, string entryName, string path, CancellationToken cancellationToken)
    {
        var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        await using var output = new StreamWriter(entry.Open(), Utf8);

        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var input = new StreamReader(stream, Utf8, detectEncodingFromByteOrderMarks: true);

        string? line;
        while ((line = await input.ReadLineAsync(cancellationToken)) is not null)
            await output.WriteLineAsync(LogSanitizer.Sanitize(line).AsMemory(), cancellationToken);
    }

    private static async Task WriteTextEntryAsync(ZipArchive zip, string entryName, string text, CancellationToken cancellationToken)
    {
        var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        await using var output = new StreamWriter(entry.Open(), Utf8);
        await output.WriteAsync(text.AsMemory(), cancellationToken);
    }

    private static string InfoText() =>
        "WinProvision — pacote de diagnóstico" + Environment.NewLine +
        $"Gerado em (UTC): {DateTimeOffset.UtcNow:O}" + Environment.NewLine +
        "Conteúdo: doctor.json, logs/ e tools/manifest.txt (sem binários de Tools/)." + Environment.NewLine +
        $"Credenciais são substituídas por {LogSanitizer.Redacted} e caminhos de usuário por {LogSanitizer.UserProfileToken}.";

    private static void DeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
            // Melhor esforço: o temporário não impede o retorno do erro real.
        }
        catch (UnauthorizedAccessException)
        {
            // Idem.
        }
    }
}
