// Entrada inspirada em UniGetUI.Avalonia.Program — Copyright (c) 2025 Martí Climent — MIT License.
// Reescrita mínima (sem CLI/TUI/IPC do UniGetUI). Ver THIRD-PARTY-NOTICES.md (BLOCO-31).
using Avalonia;
using WinProvision.Gui.Shell;

namespace WinProvision.Gui;

internal static class Program
{
    /// <summary>Instância única, ativa só no modo segundo plano; vive até o processo terminar.</summary>
    internal static SingleInstance? Instance { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        // BLOCO-113: com o modo ligado, uma segunda abertura só traz a janela da instância que está na bandeja.
        if (BackgroundMode.ReadBool(RenderingPolicy.DefaultSettingsPath(), "interface", "keepRunningInBackground", false))
        {
            var instance = new SingleInstance();
            if (!instance.TryAcquire())
            {
                instance.Dispose();
                return 0;
            }

            Instance = instance;
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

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
