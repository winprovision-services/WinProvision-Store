using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;

namespace WinProvision.Platform.Scheduler;

/// <summary>
/// Tarefa <c>CleanupCache</c> do agendador: apaga instaladores e arquivos temporários antigos das pastas de cache do
/// próprio WinProvision. Só mexe nas pastas informadas pela raiz de composição, nunca sobe para diretórios-pai
/// e ignora links simbólicos (não segue nem apaga o destino).
/// </summary>
public sealed class CacheCleanupRunner(IReadOnlyList<string> directories, TimeSpan minimumAge, TimeProvider? clock = null)
    : IMaintenanceTaskRunner
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public MaintenanceTaskKind Kind => MaintenanceTaskKind.CleanupCache;

    public Task<OperationResult> RunAsync(bool background, CancellationToken cancellationToken = default)
    {
        var limit = _clock.GetUtcNow().UtcDateTime - minimumAge;
        long freed = 0;
        var removed = 0;
        var failed = 0;

        foreach (var directory in directories)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Directory.Exists(directory))
                continue;

            Sweep(directory, limit, ref freed, ref removed, ref failed, cancellationToken);
        }

        var message = $"limpeza concluída: {removed} arquivo(s), {freed / 1024.0 / 1024.0:0.#} MB liberados.";
        return Task.FromResult(failed == 0
            ? OperationResult.Ok(message)
            : OperationResult.Fail(OperationErrorCode.Unknown, $"{message} {failed} arquivo(s) em uso não puderam ser removidos."));
    }

    private static void Sweep(string directory, DateTime limitUtc, ref long freed, ref int removed, ref int failed, CancellationToken ct)
    {
        foreach (var path in Directory.EnumerateFileSystemEntries(directory))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    continue;

                if ((attributes & FileAttributes.Directory) != 0)
                {
                    Sweep(path, limitUtc, ref freed, ref removed, ref failed, ct);
                    if (!Directory.EnumerateFileSystemEntries(path).Any())
                        Directory.Delete(path);
                    continue;
                }

                var info = new FileInfo(path);
                if (info.LastWriteTimeUtc > limitUtc)
                    continue;

                var length = info.Length;
                info.Delete();
                freed += length;
                removed++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failed++;
            }
        }
    }
}
