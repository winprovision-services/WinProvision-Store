namespace WinProvision.Core.Storage;

/// <summary>Diz se um programa instalado foi registrado por um instalador que não é o Windows Installer (MSI).</summary>
public interface IInstallTechnologyProbe
{
    bool IsNonMsiInstall(string? displayName, string? version);
}
