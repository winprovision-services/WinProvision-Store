using Avalonia.Controls;

namespace WinProvision.Gui.Shared.Dialogs;

/// <summary>Janela que apresenta um diálogo sobre o próprio conteúdo (o ImmersiveDialog do UniGetUI).</summary>
public interface IModalHost
{
    /// <summary>Mostra o conteúdo e só conclui quando ele for fechado.</summary>
    Task ShowModalAsync(ModalContent modal);
}

/// <summary>Conteúdo do diálogo, com o título e o tamanho máximo do cartão.</summary>
public sealed class ModalContent(Control view, string title, double maxWidth, double maxHeight)
{
    public Control View { get; } = view;

    public string Title { get; } = title;

    public double MaxWidth { get; } = maxWidth;

    public double MaxHeight { get; } = maxHeight;

    public event EventHandler? CloseRequested;

    public void Close() => CloseRequested?.Invoke(this, EventArgs.Empty);
}
