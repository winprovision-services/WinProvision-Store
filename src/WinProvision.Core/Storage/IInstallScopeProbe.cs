namespace WinProvision.Core.Storage;

/// <summary>Tells whether an installed program was installed for all users, so changing it needs administrator rights.</summary>
public interface IInstallScopeProbe
{
    bool IsMachineWide(string packageId, string? displayName);
}
