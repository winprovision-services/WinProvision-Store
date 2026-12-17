// Fila portada de UniGetUI.PackageOperations.AbstractOperation — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-78).
using WinProvision.Contracts.Providers;

namespace WinProvision.Orchestration;

/// <summary>
/// Fila das mutações: até <see cref="Limit"/> ao mesmo tempo, na ordem de chegada, com reordenação de quem espera.
/// Provedores que não aceitam duas operações juntas (Microsoft Store, como no UniGetUI) rodam uma por vez.
/// </summary>
internal sealed class OperationQueue
{
    public const int MaxLimit = 20;

    private sealed record Entry(OperationRun Run)
    {
        public TaskCompletionSource Granted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool SkipQueue { get; set; }
    }

    private readonly Lock _gate = new();
    private readonly List<Entry> _waiting = [];
    private readonly List<Entry> _running = [];
    private int _limit = 1;

    public int Limit
    {
        get
        {
            lock (_gate)
                return _limit;
        }
        set
        {
            lock (_gate)
            {
                _limit = Math.Clamp(value, 1, MaxLimit);
                Pump();
            }
        }
    }

    /// <summary>Entra na fila e espera a vez. Quem recebe a vez precisa chamar <see cref="Release"/>.</summary>
    public async Task EnterAsync(OperationRun run, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entry = new Entry(run);
        Task granted;
        lock (_gate)
        {
            // O que o usuário pede passa na frente do que o app iniciou sozinho, como no UniGetUI.
            var background = run.Description.Background ? -1 : _waiting.FindIndex(item => item.Run.Description.Background);
            _waiting.Insert(background < 0 ? _waiting.Count : background, entry);
            Pump();
            granted = entry.Granted.Task;
        }

        using var registration = cancellationToken.Register(() =>
        {
            lock (_gate)
            {
                if (_waiting.Remove(entry))
                    entry.Granted.TrySetCanceled(cancellationToken);
            }
        });
        await granted.ConfigureAwait(false);
    }

    public void Release(OperationRun run)
    {
        lock (_gate)
        {
            _running.RemoveAll(entry => entry.Run == run);
            Pump();
        }
    }

    /// <summary>Começa já, mesmo acima do limite.</summary>
    public void RunNow(OperationRun run) => Move(run, 0, skipQueue: true);

    /// <summary>Passa para a frente de quem espera.</summary>
    public void RunNext(OperationRun run) => Move(run, 0, skipQueue: false);

    /// <summary>Vai para o fim da fila.</summary>
    public void RunLast(OperationRun run) => Move(run, int.MaxValue, skipQueue: false);

    private void Move(OperationRun run, int position, bool skipQueue)
    {
        lock (_gate)
        {
            var entry = _waiting.Find(item => item.Run == run);
            if (entry is null)
                return;

            entry.SkipQueue |= skipQueue;
            _waiting.Remove(entry);
            _waiting.Insert(Math.Min(position, _waiting.Count), entry);
            Pump();
        }
    }

    private void Pump()
    {
        for (var i = 0; i < _waiting.Count; i++)
        {
            var entry = _waiting[i];
            if ((!entry.SkipQueue && _running.Count >= _limit) || IsProviderBusy(entry.Run))
                continue;

            _waiting.RemoveAt(i--);
            _running.Add(entry);
            entry.Granted.TrySetResult();
        }
    }

    private bool IsProviderBusy(OperationRun run) =>
        run.Identity.ProviderId.Equals(ProviderIds.MicrosoftStore, StringComparison.OrdinalIgnoreCase)
        && _running.Exists(other => other.Run.Identity.ProviderId.Equals(run.Identity.ProviderId, StringComparison.OrdinalIgnoreCase));
}
