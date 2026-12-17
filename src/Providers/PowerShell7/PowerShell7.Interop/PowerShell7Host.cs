using WinProvision.Core.Process;
using WinProvision.Core.Security;
using WinProvision.Engine.Base.PowerShell;
using Windows.Management.Deployment;

namespace WinProvision.Providers.PowerShell7.Interop;

public static class PowerShell7Identity
{
    public const string ProviderId = "pwsh";

    /// <summary>Folder under Documents and Program Files that holds this edition's modules.</summary>
    public const string ModulesFolder = "PowerShell";
}

/// <summary>
/// PowerShell 7.x from the MSI, the MSIX package (winget/Store) or the machine PATH. Only admin-writable locations or
/// Microsoft-signed files are accepted, because this executable may run elevated; the per-user WindowsApps alias is
/// deliberately ignored.
/// </summary>
public sealed class PowerShell7Host(IProcessRunner runner) : PowerShellHost(runner)
{
    public override string? ResolveExecutable()
    {
        if (ResolveCustomExecutable() is { } custom)
            return custom;

        var installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "pwsh.exe");
        if (File.Exists(installed))
            return installed;

        if (FindMsixExecutable() is { } packaged)
            return packaged;

        return (Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine) ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(folder => Path.Combine(folder, "pwsh.exe"))
            .FirstOrDefault(path => AuthenticodeVerifier.IsSignedBy(path, "Microsoft Corporation"));
    }

    /// <summary>The package folder under <c>Program Files\WindowsApps</c>, as Windows itself reports it.</summary>
    private static string? FindMsixExecutable()
    {
        try
        {
            return new PackageManager()
                .FindPackagesForUser(string.Empty, "Microsoft.PowerShell_8wekyb3d8bbwe")
                .Select(package => Path.Combine(package.InstalledLocation.Path, "pwsh.exe"))
                .FirstOrDefault(File.Exists);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}
