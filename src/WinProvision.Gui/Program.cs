// Entrada inspirada em UniGetUI.Avalonia.Program — Copyright (c) 2025 Martí Climent — MIT License.
// Reescrita mínima (sem CLI/TUI/IPC do UniGetUI). Ver THIRD-PARTY-NOTICES.md (BLOCO-31).
using Avalonia;
using WinProvision.Gui.Shell;

namespace WinProvision.Gui;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
        => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    // Configuração do Avalonia, também usada pelo designer visual.
    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();

        // BLOCO-112: sem GPU de hardware o desenho por software evita uma janela lenta ou em branco.
        if (OperatingSystem.IsWindows() && RenderingPolicy.ShouldUseSoftwareRendering())
            builder = builder.With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] });

        return builder;
    }
}
