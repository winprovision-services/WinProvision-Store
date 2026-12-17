using Avalonia;
using Avalonia.Controls;

namespace WinProvision.Gui.Shared.Controls;

/// <summary>
/// Marca um controle de linha/cartão para carregamento preguiçoso do ícone do pacote.
/// Por enquanto é apenas o contrato do XAML: o ícone vem de <c>PackageWrapper.IconBitmap</c>
/// (vazio até o BLOCO-32c ligar os ícones do motor).
/// </summary>
public sealed class PackageIconLoader : AvaloniaObject
{
    public static readonly AttachedProperty<bool> TrackProperty =
        AvaloniaProperty.RegisterAttached<PackageIconLoader, Control, bool>("Track");

    public static void SetTrack(Control element, bool value) => element.SetValue(TrackProperty, value);

    public static bool GetTrack(Control element) => element.GetValue(TrackProperty);
}

/// <summary>
/// Marca uma célula de valor (tamanho, data, host do instalador) para carregamento preguiçoso.
/// Por enquanto é apenas o contrato do XAML; os valores ainda são placeholders em <c>PackageWrapper</c>.
/// </summary>
public sealed class PackageRowValueLoader : AvaloniaObject
{
    public static readonly AttachedProperty<bool> TrackProperty =
        AvaloniaProperty.RegisterAttached<PackageRowValueLoader, Control, bool>("Track");

    public static void SetTrack(Control element, bool value) => element.SetValue(TrackProperty, value);

    public static bool GetTrack(Control element) => element.GetValue(TrackProperty);
}
