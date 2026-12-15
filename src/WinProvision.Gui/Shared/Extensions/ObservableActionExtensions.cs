namespace WinProvision.Gui.Shared.Extensions;

/// <summary>Assina um <see cref="IObservable{T}"/> com um delegado simples (sem depender de System.Reactive).</summary>
public static class ObservableActionExtensions
{
    public static IDisposable SubscribeTo<T>(this IObservable<T> source, Action<T> onNext) =>
        source.Subscribe(new ActionObserver<T>(onNext));

    private sealed class ActionObserver<T>(Action<T> onNext) : IObserver<T>
    {
        public void OnNext(T value) => onNext(value);

        public void OnError(Exception error) { }

        public void OnCompleted() { }
    }
}
