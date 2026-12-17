// Entrada inspirada em UniGetUI.Avalonia.Program — Copyright (c) 2025 Martí Climent — MIT License.
// Reescrita mínima (sem CLI/TUI/IPC do UniGetUI). Ver THIRD-PARTY-NOTICES.md (BLOCO-31).
using System.Runtime.InteropServices;
using Avalonia;
using WinProvision.Gui.Shell;

namespace WinProvision.Gui;

internal static partial class Program
{
    /// <summary>Instância única, ativa só no modo segundo plano; vive até o processo terminar.</summary>
    internal static SingleInstance? Instance { get; private set; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMessage
    {
        public nint Window;
        public uint Message;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public int X;
        public int Y;
    }

    [LibraryImport("user32.dll", EntryPoint = "PeekMessageW", SetLastError = false)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekMessage(out NativeMessage message, nint window, uint min, uint max, uint remove);

    /// <summary>
    /// Cria a fila de mensagens da thread principal logo na entrada. O Windows mantém o cursor "iniciando aplicativo"
    /// (seta com ampulheta) até o processo consultar a fila; sem isso ele dura toda a inicialização do Avalonia e dos serviços.
    /// </summary>
    private static void SignalStartupComplete()
    {
        if (OperatingSystem.IsWindows())
            _ = PeekMessage(out _, 0, 0, 0, 0);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        SignalStartupComplete();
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
