using Avalonia.Controls;
using WinProvision.Gui.Shared.Controls;

namespace WinProvision.Gui.Features.History;

/// <summary>Itens de menu com ícone Fluent, usados pelo painel e pelo histórico.</summary>
public static class OperationMenu
{
    public static MenuItem Item(string header, string icon, Action onClick, bool enabled = true)
    {
        var item = new MenuItem
        {
            Header = header,
            IsEnabled = enabled,
            Icon = new SvgIcon { Path = OperationText.Icon(icon), Width = 16, Height = 16 },
        };
        item.Click += (_, _) => onClick();
        return item;
    }
}
