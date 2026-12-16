// O que o painel de opções precisa do resto do app. Preenchido na composição; sem isso os controles ficam inertes.
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Settings;
using WinProvision.Core.Storage;

namespace WinProvision.Gui.Shared.Dialogs;

public static class InstallOptionsHost
{
    public static ISettingsStore? Settings { get; set; }

    public static IgnoredUpdatesStore? Ignored { get; set; }

    public static Func<PackageIdentity, Task<IReadOnlyList<string>>>? ListVersions { get; set; }

    /// <summary>Abre as preferências do gerenciador (parâmetro: id do provedor).</summary>
    public static Action<string>? OpenManagerSettings { get; set; }

    /// <summary>Abre Configurações &gt; Administrador.</summary>
    public static Action? OpenSecuritySettings { get; set; }

    public static Action? IgnoredChanged { get; set; }
}
