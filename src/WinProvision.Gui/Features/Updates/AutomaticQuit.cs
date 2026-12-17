// Comportamento inspirado em UniGetUI.Avalonia.Infrastructure.QuitAfterAutomaticUpdates — Copyright (c) 2025 Martí Climent — MIT License.
using WinProvision.Contracts.Settings;

namespace WinProvision.Gui.Features.Updates;

/// <summary>
/// Fecha o aplicativo depois das atualizações automáticas, quando o usuário pediu. Espera as operações terminarem; com a
/// janela na tela só fecha se isso foi permitido, e nunca com trabalho não salvo.
/// </summary>
public sealed class AutomaticQuit(
    ISettingsStore settings,
    Func<bool> isBusy,
    Func<bool> isWindowOnScreen,
    Func<bool> hasUnsavedWork,
    Action quit,
    Func<Task>? wait = null)
{
    private bool _waiting;

    public async Task RequestAsync(bool nothingToInstall)
    {
        if (_waiting || !IsEnabled(await LoadAsync(), nothingToInstall))
            return;

        _waiting = true;
        try
        {
            while (isBusy())
                await (wait?.Invoke() ?? Task.Delay(TimeSpan.FromSeconds(5)));

            // As preferências podem ter mudado enquanto as operações rodavam.
            var current = await LoadAsync();
            if (IsEnabled(current, nothingToInstall)
                && (current!.QuitEvenWhenWindowOpen || !isWindowOnScreen())
                && !hasUnsavedWork())
            {
                quit();
            }
        }
        finally
        {
            _waiting = false;
        }
    }

    private async Task<AutoUpdateSettings?> LoadAsync() => (await settings.LoadAsync()).Value?.AutoUpdate;

    private static bool IsEnabled(AutoUpdateSettings? current, bool nothingToInstall) =>
        current is not null && (nothingToInstall ? current.QuitWhenNothingToInstall : current.QuitAfterUpdates);
}
