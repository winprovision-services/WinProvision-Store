using WinProvision.Store.Icons;

namespace WinProvision.Store.Services;

/// <summary>Translates operation icon IDs to the shared semantic icon set.</summary>
public static class OperationActionIconRegistry
{
    public static string? GetManagerIconUrl(string iconId) => iconId switch
    {
        "managerChocolatey" => "ms-appx:///Assets/Icons/chocolatey.svg",
        "managerOffice" => "ms-appx:///Assets/OfficeApps/ms365.png",
        "managerWinget" => "ms-appx:///Assets/Icons/winget.png",
        _ => null
    };

    public static string GetIconKey(string iconId) => iconId switch
    {
        "apps" => "action.apps",
        "document" => "action.document",
        "info" => "action.info",
        "settings" => "action.settings",
        "folderOpen" => "action.open-folder",
        "arrowClockwise" => "action.refresh",
        "shield" => "action.shield",
        "desktop" => "action.desktop",
        "dismiss" => "action.dismiss",
        "delete" => "action.delete",
        "checkmark" => "status.success",
        _ => throw new KeyNotFoundException($"Ícone de ação não registrado: {iconId}")
    };

    public static AppIconElement CreateIcon(string iconId) => AppIconFactory.Create(GetIconKey(iconId)) as AppIconElement
        ?? throw new InvalidOperationException("A fábrica de ícones retornou um tipo inesperado.");
}
