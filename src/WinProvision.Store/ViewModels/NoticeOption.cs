using CommunityToolkit.Mvvm.Input;
using WinProvision.Core.Services;

namespace WinProvision.Store.ViewModels;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class NoticeOption
{
    private readonly Action<NoticeOption> _dismiss;

    public NoticeDefinition Definition { get; }
    public string Title { get; }
    public string Message { get; }
    public string? Secondary { get; }
    public string ActionText { get; }
    public string DismissText { get; }
    public string IconKey => Definition.Severity.ToLowerInvariant() switch
    {
        "info" => WinProvision.Store.Icons.IconKeys.ActionInfo,
        "success" => WinProvision.Store.Icons.IconKeys.StatusSuccess,
        "critical" or "error" => WinProvision.Store.Icons.IconKeys.StatusError,
        _ => WinProvision.Store.Icons.IconKeys.StatusWarning
    };
    public bool IsDismissible => Definition.Dismissible
        && !Definition.Severity.Equals("critical", StringComparison.OrdinalIgnoreCase)
        && !Definition.DismissPersistence.Equals("none", StringComparison.OrdinalIgnoreCase);
    public bool HasSecondary => !string.IsNullOrWhiteSpace(Secondary);
    public bool HasAction => !string.IsNullOrWhiteSpace(Definition.ActionKey);
    public RelayCommand DismissCommand { get; }

    public NoticeOption(
        NoticeDefinition definition,
        string title,
        string message,
        string? secondary,
        Action<NoticeOption> dismiss,
        string actionText = "",
        string dismissText = "")
    {
        Definition = definition;
        Title = title;
        Message = message;
        Secondary = secondary;
        ActionText = actionText;
        DismissText = dismissText;
        _dismiss = dismiss;
        DismissCommand = new RelayCommand(() => _dismiss(this), () => IsDismissible);
    }

    public void InvokeDismiss() => DismissCommand.Execute(null);
}
