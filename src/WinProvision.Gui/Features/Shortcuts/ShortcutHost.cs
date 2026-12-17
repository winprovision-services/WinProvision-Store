using WinProvision.Contracts.Settings;

namespace WinProvision.Gui.Features.Shortcuts;

/// <summary>Decisões sobre atalhos e configurações, ligadas na inicialização para as telas de Configurações.</summary>
public static class ShortcutHost
{
    public static ShortcutVerdictStore? Store { get; set; }

    public static ISettingsStore? Settings { get; set; }

    public static StartMenuFolderStore? Folders { get; set; }

    public static StartMenuRelocator? Relocator { get; set; }
}
