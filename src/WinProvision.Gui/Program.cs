// Entrada inspirada em UniGetUI.Avalonia.Program — Copyright (c) 2025 Martí Climent — MIT License.
// Reescrita mínima (sem CLI/TUI/IPC do UniGetUI). Ver THIRD-PARTY-NOTICES.md (BLOCO-31).
using Avalonia;

namespace WinProvision.Gui;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
        => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    // Configuração do Avalonia, também usada pelo designer visual.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
