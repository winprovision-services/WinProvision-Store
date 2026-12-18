// Segundo plano e bandeja (BLOCO-113). Inspirado em UniGetUI.Avalonia.Infrastructure.TrayService e na regra de fechamento de
// MainWindow — Copyright (c) 2025 Martí Climent — MIT License. Reescrito sobre o shell do WinProvision.
using WinProvision.Platform.Localization;
using System.Text.Json;
using Avalonia.Controls;

namespace WinProvision.Gui.Shell;

/// <summary>Regras puras do modo segundo plano; a janela e a bandeja só obedecem a elas.</summary>
public static class BackgroundMode
{
    /// <summary>O ícone só existe enquanto o aplicativo fica em execução ao fechar a janela.</summary>
    public static bool TrayIconVisible(bool keepRunning, bool showTrayIcon) => keepRunning && showTrayIcon;

    /// <summary>Fechar a janela só a esconde quando foi o usuário quem fechou (X, Alt+F4) e o modo está ligado.</summary>
    public static bool ShouldHideOnClose(bool keepRunning, bool quitRequested, WindowCloseReason reason) =>
        keepRunning && !quitRequested && reason == WindowCloseReason.WindowClosing;

    public static string? KeepRunningWarning(bool keepRunning) => keepRunning
        ? null
        : Localizer.T("The WinProvision Store stops looking for updates and sending notifications until you open it again.");

    public static string? TrayIconWarning(bool keepRunning, bool showTrayIcon) => keepRunning && !showTrayIcon
        ? Localizer.T("To reopen, start WinProvision Store again. To exit, use More > Exit in the navigation menu.")
        : null;

    /// <summary>Lê um booleano de <c>settings.json</c> antes de qualquer serviço existir; ausente ou ilegível vale o padrão.</summary>
    public static bool ReadBool(string settingsPath, string section, string key, bool fallback)
    {
        try
        {
            if (!File.Exists(settingsPath) || new FileInfo(settingsPath).Length > 1024 * 1024)
                return fallback;

            using var document = JsonDocument.Parse(File.ReadAllBytes(settingsPath));
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(section, out var node)
                && node.ValueKind == JsonValueKind.Object
                && node.TryGetProperty(key, out var value)
                && value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                return value.GetBoolean();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Sem leitura, vale o padrão.
        }

        return fallback;
    }
}
