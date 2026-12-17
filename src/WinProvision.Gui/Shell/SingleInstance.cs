using System.Threading;

namespace WinProvision.Gui.Shell;

/// <summary>
/// Instância única enquanto o aplicativo fica em segundo plano (BLOCO-113): abrir o atalho de novo traz a janela da
/// instância escondida em vez de criar outra. Só vale com o modo ligado; falhas de permissão (instância elevada)
/// deixam o aplicativo abrir normalmente.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\WinProvision.Store.Gui";
    private const string ShowEventName = @"Local\WinProvision.Store.Gui.Show";

    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private bool _disposed;

    /// <summary><c>true</c> quando este processo é o primeiro; <c>false</c> quando já havia outro (e ele foi avisado).</summary>
    public bool TryAcquire()
    {
        try
        {
            _mutex = new Mutex(initiallyOwned: true, MutexName, out var created);
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            if (created)
                return true;

            _showEvent.Set();
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
        catch (IOException)
        {
            return true;
        }
    }

    /// <summary>Executa <paramref name="show"/> (em outra thread) sempre que uma nova instância pedir a janela.</summary>
    public void ListenForShow(Action show)
    {
        var handle = _showEvent;
        if (handle is null)
            return;

        var thread = new Thread(() =>
        {
            try
            {
                while (!_disposed && handle.WaitOne())
                {
                    if (_disposed)
                        break;
                    show();
                }
            }
            catch (ObjectDisposedException)
            {
            }
        })
        { IsBackground = true, Name = "WinProvision.ShowSignal" };
        thread.Start();
    }

    public void Dispose()
    {
        _disposed = true;
        try
        {
            _showEvent?.Set();
            _mutex?.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // O mutex pertence a outra thread: o sistema o libera ao encerrar o processo.
        }

        _mutex?.Dispose();
        _showEvent?.Dispose();
    }
}
