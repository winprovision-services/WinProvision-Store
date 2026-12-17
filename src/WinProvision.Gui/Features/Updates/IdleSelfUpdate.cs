// Comportamento inspirado em UniGetUI.Avalonia.Infrastructure.AvaloniaAutoUpdater (instalar quando ocioso) — Copyright (c) 2025 Martí Climent — MIT License.
using WinProvision.Contracts.Notifications;
using WinProvision.Contracts.Settings;
using WinProvision.Contracts.Updates;

namespace WinProvision.Gui.Features.Updates;

/// <summary>
/// "Instalar as atualizações do aplicativo quando ele estiver ocioso": com a janela fora da tela e nenhuma operação em
/// andamento, instala a nova versão e fecha o app. Sem permissão de administrador a instalação abriria um UAC sem o
/// usuário por perto, então nesse caso só avisa (uma vez por versão).
/// </summary>
public sealed class IdleSelfUpdate(
    ISettingsStore settings,
    IAppSelfUpdater updater,
    INotificationService notifications,
    Func<bool> isBusy,
    Func<bool> isWindowOnScreen,
    Func<bool> hasUnsavedWork,
    Func<bool> isElevated,
    Action quit)
{
    private string? _notifiedVersion;

    /// <summary>Uma passada; chamada pelo cronômetro do aplicativo. Devolve <c>true</c> quando pediu para fechar.</summary>
    public async Task<bool> TickAsync(CancellationToken cancellationToken = default)
    {
        var loaded = (await settings.LoadAsync(cancellationToken)).Value?.AutoUpdate;
        if (loaded is not { SelfUpdateEnabled: true, InstallWhenIdle: true }
            || isBusy() || isWindowOnScreen() || hasUnsavedWork())
        {
            return false;
        }

        var check = await updater.CheckAsync(cancellationToken);
        if (check.Value is not { UpdateAvailable: true, LatestVersion: { } version })
            return false;

        if (!isElevated())
        {
            if (_notifiedVersion != version)
            {
                _notifiedVersion = version;
                await notifications.NotifyAsync(new AppNotification(
                    "Atualização do WinProvision Store",
                    $"A versão {version} está disponível. Abra o aplicativo e use Verificar agora para instalar.",
                    NotificationSeverity.Info, "autoupdate.self.idle", Category: NotificationCategory.Updates), cancellationToken);
            }

            return false;
        }

        // Pode ter mudado durante a consulta.
        if (isBusy() || isWindowOnScreen() || hasUnsavedWork())
            return false;

        var applied = await updater.ApplyAsync(cancellationToken);
        if (!applied.IsSuccess)
            return false;

        quit();
        return true;
    }
}
