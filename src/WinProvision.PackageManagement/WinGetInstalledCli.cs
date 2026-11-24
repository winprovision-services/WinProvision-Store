using Windows.Management.Deployment;
using WinProvision.Providers.WinGet.Cli.Discovery;

namespace WinProvision.PackageManagement;

public static class WinGetInstalledCli
{
    public static string? ResolveForElevation()
    {
        var discovery = new WinGetCliDiscovery();
        try
        {
            return discovery.FindPackaged(new PackageManager().FindPackagesForUser(string.Empty)
                .Select(package => package.Id.FullName)
                .Select(name => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps", name)))
                ?? discovery.FindPackaged();
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            return discovery.FindPackaged();
        }
    }
}
