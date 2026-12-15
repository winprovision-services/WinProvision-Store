// Porte adaptado de UniGetUI.Avalonia — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-31).
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace WinProvision.Gui.Shared.Styles;

public partial class WindowsMicaStyles : ResourceDictionary
{
    public WindowsMicaStyles()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
