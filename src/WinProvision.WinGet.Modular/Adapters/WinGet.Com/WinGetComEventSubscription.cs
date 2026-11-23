namespace WinProvision.Adapters.WinGet.Com;

internal sealed class WinGetComEventSubscription : IDisposable
{
    private Action? _remove;

    private WinGetComEventSubscription(Action remove) => _remove = remove;

    public static IDisposable Subscribe<THandler>(Action<THandler> add, Action<THandler> remove, THandler handler)
        where THandler : Delegate
    {
        ArgumentNullException.ThrowIfNull(handler);
        var subscription = new WinGetComEventSubscription(() => remove(handler));
        add(handler);
        return subscription;
    }

    public void Dispose() => Interlocked.Exchange(ref _remove, null)?.Invoke();
}
