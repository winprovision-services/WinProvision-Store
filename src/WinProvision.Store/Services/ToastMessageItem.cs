using System.ComponentModel;
using Microsoft.UI.Xaml.Media;

namespace WinProvision.Store.Services;

public sealed partial class ToastMessageItem(
    string id,
    string dedupeKey,
    string title,
    string message,
    string iconKey,
    Brush accentBrush,
    Func<string, int, string>? formatRepeat,
    Func<int, string>? formatPending,
    Func<string>? closeLabel) : INotifyPropertyChanged
{
    public string Id { get; } = id;
    public string DedupeKey { get; } = dedupeKey;
    public string Title { get; } = title;
    private readonly string _message = message;
    public string Message => Count > 1
        ? formatRepeat?.Invoke(_message, Count) ?? $"{_message} ({Count})"
        : _message;
    public string CloseLabel => closeLabel?.Invoke() ?? string.Empty;
    public string IconKey { get; } = iconKey;
    public Brush AccentBrush { get; } = accentBrush;
    private int _count = 1;
    private int _pendingCount;
    public int Count
    {
        get => _count;
        set
        {
            if (_count == value) return;
            _count = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Message)));
        }
    }
    public int PendingCount
    {
        get => _pendingCount;
        set
        {
            if (_pendingCount == value) return;
            _pendingCount = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PendingCount)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PendingSummary)));
        }
    }

    public string PendingSummary => PendingCount switch
    {
        > 0 => formatPending?.Invoke(PendingCount) ?? string.Empty,
        _ => string.Empty
    };

    public event PropertyChangedEventHandler? PropertyChanged;
}
