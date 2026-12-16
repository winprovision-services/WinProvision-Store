using System.Text;
using WinProvision.Contracts.Diagnostics;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Diagnostics;

namespace WinProvision.Platform.Logs;

/// <summary>
/// Lê os logs rotacionados em streaming. Para o <c>tail</c> mantém apenas uma janela de <c>N</c> linhas por fonte,
/// então a memória usada depende de <c>N</c> e não do tamanho do arquivo.
/// </summary>
public sealed class LogReaderService(string logDirectory) : ILogReader
{
    /// <summary>Limite superior de linhas em uma consulta (mesmo teto da CLI).</summary>
    public const int MaxLines = 1000;

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly string _directory = Path.GetFullPath(
        string.IsNullOrWhiteSpace(logDirectory) ? throw new ArgumentException("Pasta de logs obrigatória.", nameof(logDirectory)) : logDirectory);

    public Task<OperationResult<IReadOnlyList<LogSourceInfo>>> ListAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var sources = new List<LogSourceInfo>();
            foreach (var source in LogSources.Known)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var segments = LogFileLayout.SegmentsOf(_directory, source);
                var bytes = segments.Sum(path => new FileInfo(path).Length);
                var rotated = segments.Count(path => !path.EndsWith(source + ".log", StringComparison.Ordinal));
                sources.Add(new LogSourceInfo(source, segments.Count > 0, bytes, rotated));
            }

            return Task.FromResult(OperationResults.Ok<IReadOnlyList<LogSourceInfo>>(sources));
        }
        catch (UnauthorizedAccessException)
        {
            return Task.FromResult(OperationResults.Fail<IReadOnlyList<LogSourceInfo>>(
                OperationErrorCode.ElevationRequired, "acesso negado à pasta de logs. Execute como administrador."));
        }
        catch (IOException ex)
        {
            return Task.FromResult(OperationResults.Fail<IReadOnlyList<LogSourceInfo>>(
                OperationErrorCode.Unknown, $"falha ao listar logs: {ex.Message}"));
        }
    }

    public async Task<OperationResult<IReadOnlyList<LogEntry>>> TailAsync(LogQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.Lines is < 1 or > MaxLines)
            return OperationResults.Fail<IReadOnlyList<LogEntry>>(OperationErrorCode.InvalidArgument,
                $"o número de linhas deve estar entre 1 e {MaxLines}.");

        if (query.Source is not null && !LogSources.Known.Contains(query.Source))
            return OperationResults.Fail<IReadOnlyList<LogEntry>>(OperationErrorCode.InvalidArgument,
                $"fonte de log desconhecida: '{query.Source}'.");

        try
        {
            var sources = query.Source is null ? LogSources.Known : new[] { query.Source };
            var collected = new List<LogEntry>();
            foreach (var source in sources)
                collected.AddRange(await TailSourceAsync(source, query, cancellationToken));

            // Com várias fontes, intercala por data. Linhas sem data ficam como "mais antigas" (ordenação estável).
            var ordered = sources.Count > 1
                ? collected.OrderBy(entry => entry.Timestamp ?? DateTimeOffset.MinValue).ToList()
                : collected;

            var window = ordered.Count > query.Lines ? ordered.GetRange(ordered.Count - query.Lines, query.Lines) : ordered;
            var sanitized = window
                .Select(entry => entry with { Module = LogSanitizer.Sanitize(entry.Module), Message = LogSanitizer.Sanitize(entry.Message) })
                .ToList();

            return OperationResults.Ok<IReadOnlyList<LogEntry>>(sanitized);
        }
        catch (UnauthorizedAccessException)
        {
            return OperationResults.Fail<IReadOnlyList<LogEntry>>(OperationErrorCode.ElevationRequired,
                "acesso negado aos logs. Execute como administrador.");
        }
        catch (IOException ex)
        {
            return OperationResults.Fail<IReadOnlyList<LogEntry>>(OperationErrorCode.Unknown,
                $"falha ao ler logs: {ex.Message}");
        }
    }

    public Task<OperationResult> ClearAsync(string? source, CancellationToken cancellationToken = default)
    {
        if (source is not null && !LogSources.Known.Contains(source))
            return Task.FromResult(OperationResult.Fail(OperationErrorCode.InvalidArgument, $"fonte de log desconhecida: '{source}'."));

        try
        {
            var targets = source is null ? LogSources.Known : new[] { source };
            var deleted = 0;
            foreach (var name in targets)
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var path in LogFileLayout.SegmentsOf(_directory, name))
                {
                    File.Delete(path);
                    deleted++;
                }
            }

            return Task.FromResult(OperationResult.Ok($"{deleted} arquivo(s) de log removido(s)."));
        }
        catch (UnauthorizedAccessException)
        {
            return Task.FromResult(OperationResult.ElevationRequired("acesso negado aos logs. Execute como administrador."));
        }
        catch (IOException ex)
        {
            // Arquivo em uso por outro processo, por exemplo: nada é apagado parcialmente sem aviso.
            return Task.FromResult(OperationResult.Fail(OperationErrorCode.Unknown, $"falha ao limpar logs: {ex.Message}"));
        }
    }

    private async Task<List<LogEntry>> TailSourceAsync(string source, LogQuery query, CancellationToken cancellationToken)
    {
        var window = new Queue<LogEntry>(query.Lines);
        foreach (var path in LogFileLayout.SegmentsOf(_directory, source))
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                bufferSize: 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var reader = new StreamReader(stream, Utf8, detectEncodingFromByteOrderMarks: true);

            string? line;
            while ((line = await reader.ReadLineAsync(cancellationToken)) is not null)
            {
                var entry = LogLineParser.Parse(source, line);
                if (query.MinimumSeverity is { } minimum && (entry.Severity is null || entry.Severity < minimum))
                    continue;

                if (window.Count == query.Lines)
                    window.Dequeue();

                window.Enqueue(entry);
            }
        }

        return window.ToList();
    }
}
