using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Store.ViewModels;

namespace WinProvision.Store.Controls;

public sealed partial class NoticeBar : UserControl
{
    private NoticeOption? Option => DataContext as NoticeOption;
    public string NoticeIconKey => Option?.IconKey ?? string.Empty;
    public string NoticeTitle => Option?.Title ?? string.Empty;
    public string NoticeMessage => Option?.Message ?? string.Empty;
    public string? NoticeSecondary => Option?.Secondary;
    public bool HasSecondary => Option?.HasSecondary == true;
    public string ActionText => Option?.ActionText ?? string.Empty;
    public bool HasAction => Option?.HasAction == true;
    public bool IsDismissible => Option?.IsDismissible == true;
    public RelayCommand? DismissCommand => Option?.DismissCommand;
    public string DismissText => Option?.DismissText ?? string.Empty;

    public NoticeBar()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Bindings.Update();
    }

    public event EventHandler<string>? ActionInvoked;

    private void ActionButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is NoticeOption { HasAction: true } notice)
            ActionInvoked?.Invoke(this, notice.Definition.ActionKey!);
    }
}
