// Textos e ícones por tipo de operação. Comportamento portado do UniGetUI — Copyright (c) 2025 Martí Climent — MIT License.
using WinProvision.Platform.Localization;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Features.History;

public static class OperationText
{
    public static string Kind(string action) => action switch
    {
        "install" => Localizer.T("Installation"),
        "upgrade" => Localizer.T("Update (history)"),
        "uninstall" => Localizer.T("Uninstallation"),
        "download" => "Download",
        "source-add" => Localizer.T("Source addition"),
        "source-remove" => Localizer.T("Source removal"),
        _ => action,
    };

    public static string Title(string action, string name) => string.Format(Localizer.T("{0} of {1}"), Kind(action), name);

    public static string Success(OperationRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.Action switch
        {
            "install" => string.Format(Localizer.T("{0} was installed successfully"), run.Description.Name),
            "upgrade" => string.Format(Localizer.T("{0} was updated successfully"), run.Description.Name),
            "uninstall" => string.Format(Localizer.T("{0} was uninstalled successfully"), run.Description.Name),
            "download" => string.Format(Localizer.T("The installer for {0} was downloaded"), run.Description.Name),
            "source-add" => string.Format(Localizer.T("The source {0} was added"), run.Description.Name),
            "source-remove" => string.Format(Localizer.T("The source {0} was removed"), run.Description.Name),
            _ => Localizer.T("Operation completed"),
        };
    }

    public static string Failure(OperationRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.Action switch
        {
            "install" => string.Format(Localizer.T("The installation of {0} failed"), run.Description.Name),
            "upgrade" => string.Format(Localizer.T("The update of {0} failed"), run.Description.Name),
            "uninstall" => string.Format(Localizer.T("The uninstallation of {0} failed"), run.Description.Name),
            "download" => string.Format(Localizer.T("The download of {0} failed"), run.Description.Name),
            "source-add" => string.Format(Localizer.T("Could not add the source {0}"), run.Description.Name),
            "source-remove" => string.Format(Localizer.T("Could not remove the source {0}"), run.Description.Name),
            _ => Localizer.T("The operation failed"),
        };
    }

    public static string Icon(string file) => $"avares://WinProvision.Gui/Assets/Icons/fluent/mcp/{file}";

    public static string IconPath(string action) => Icon(action switch
    {
        "install" => "arrow_import_20_regular.svg",
        "upgrade" => "arrow_sync_20_regular.svg",
        "uninstall" => "dismiss_16_regular.svg",
        "download" or "source-add" => "arrow_import_20_regular.svg",
        "source-remove" => "dismiss_16_regular.svg",
        _ => "history_20_regular.svg",
    });
}
