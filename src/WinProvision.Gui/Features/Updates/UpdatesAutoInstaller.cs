// Porte adaptado de UniGetUI.Avalonia.Views.SoftwarePages.SoftwareUpdatesPage (WhenPackagesLoaded) — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
using WinProvision.Contracts.Notifications;
using WinProvision.Contracts.Settings;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Features.Updates;

/// <summary>
/// Depois de cada verificação: instala sozinho quando <c>autoUpdate.enabled</c> está ligado (uma tentativa por versão, e
/// nunca na bateria, na economia de bateria ou em conexão limitada); caso contrário, avisa que há atualizações.
/// </summary>
public sealed class UpdatesAutoInstaller(
    ISettingsStore settings,
    Func<List<PackageRow>, Task> install,
    Func<bool> shouldDefer,
    INotificationService? notifications = null)
{
    public const string NotificationTag = "updates.available";

    private readonly HashSet<string> _attempted = new(StringComparer.Ordinal);
    private string _lastNotified = "";

    public async Task HandleAsync(IReadOnlyList<PackageRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0)
            return;

        var loaded = await settings.LoadAsync();
        var config = loaded.IsSuccess ? loaded.Value : null;

        if (config?.AutoUpdate.Enabled == true && !shouldDefer())
        {
            var ignored = new HashSet<string>(config.Packages.IgnoredPackages, StringComparer.OrdinalIgnoreCase);
            var targets = rows
                .Where(row => !ignored.Contains(row.Id) && !ignored.Contains($"{row.Identity.ProviderId}:{row.Id}"))
                .Where(row => !config.AutoUpdate.OnlyMarked || InstallOptionsStore.Load(row).AutoUpdate)
                .Where(row => !_attempted.Contains(Signature(row)))
                .ToList();
            if (targets.Count > 0)
            {
                _attempted.UnionWith(targets.Select(Signature));
                await NotifyAsync("Atualizando pacotes", Describe(targets));
                await install(targets);
                return;
            }
        }

        rows = rows.Where(row => !ManagerPreferencesStore.Get(row.Identity.ProviderId).IgnoreNotifications).ToList();
        if (rows.Count == 0)
            return;

        var signature = string.Join('\n', rows.Select(Signature).Order(StringComparer.Ordinal));
        if (signature == _lastNotified)
            return;

        // Só memoriza o que foi exibido: com a janela na tela, o aviso ainda vale na próxima verificação.
        if (await NotifyAsync("Atualizações disponíveis", Describe(rows)))
            _lastNotified = signature;
    }

    private static string Signature(PackageRow row) => row.RowKey + "@" + row.NewVersionString;

    private static string Describe(IReadOnlyList<PackageRow> rows) =>
        rows.Count == 1 ? rows[0].Name : $"{rows.Count} pacotes: {string.Join(", ", rows.Take(3).Select(row => row.Name))}";

    private async Task<bool> NotifyAsync(string title, string message)
    {
        if (notifications is null)
            return false;

        var result = await notifications.NotifyAsync(new AppNotification(
            title, message, NotificationSeverity.Info, NotificationTag, Category: NotificationCategory.Updates));
        return result.Value == NotificationOutcome.Delivered;
    }
}
