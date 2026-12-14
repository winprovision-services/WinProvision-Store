using WinProvision.Contracts.Operations;
using WinProvision.Core.Process;

namespace WinProvision.Providers.Provisioning.AppxCleanup;

/// <summary>
/// Where an Appx package is removed from.
/// <see cref="Provisioned"/> removes the image-level provisioned package (<c>SetupComplete</c>, SYSTEM, all future users).
/// <see cref="CurrentUser"/> removes the package registered for the logged-on user (<c>FirstLogon</c>).
/// </summary>
public enum AppxRemovalScope
{
    Provisioned = 0,
    CurrentUser = 1
}

/// <summary>Packages that must never be removed, regardless of what a profile requests.</summary>
public static class AppxAllowlist
{
    /// <summary>Family-name prefixes. A package is protected when its name equals a prefix or continues with <c>.</c> or <c>_</c>.</summary>
    public static readonly IReadOnlyList<string> ProtectedPrefixes =
    [
        "Microsoft.DesktopAppInstaller",
        "Microsoft.WindowsStore",
        "Microsoft.VCLibs",
        "Microsoft.UI.Xaml"
    ];

    public static bool IsProtected(string packageName)
    {
        if (string.IsNullOrEmpty(packageName))
            return false;

        foreach (var prefix in ProtectedPrefixes)
        {
            if (!packageName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;

            if (packageName.Length == prefix.Length || packageName[prefix.Length] is '.' or '_')
                return true;
        }

        return false;
    }
}

/// <summary>Outcome of a cleanup pass. Protected or invalid names never reach the shell.</summary>
public sealed record AppxCleanupReport(
    IReadOnlyList<string> Removed,
    IReadOnlyList<string> Skipped,
    IReadOnlyList<string> Failed);

/// <summary>
/// Removes Appx packages through the shared process runner (PowerShell Appx cmdlets). Names are validated against the
/// Appx full-name character set before they are placed in a command line, so no shell syntax can be injected.
/// </summary>
public sealed class AppxCleanupService(IProcessRunner processRunner, string powerShellPath = "powershell.exe")
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(5);
    private const int MaxPackagesPerCall = 200;

    private readonly IProcessRunner _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
    private readonly string _powerShellPath = powerShellPath;

    public async Task<OperationResult<AppxCleanupReport>> RemoveAsync(
        AppxRemovalScope scope,
        IReadOnlyList<string> packageNames,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(packageNames);
        if (!Enum.IsDefined(scope))
            return OperationResults.Fail<AppxCleanupReport>(OperationErrorCode.InvalidArgument, "Escopo de remoção Appx inválido.");
        if (packageNames.Count > MaxPackagesPerCall)
            return OperationResults.Fail<AppxCleanupReport>(OperationErrorCode.InvalidArgument, $"Máximo de {MaxPackagesPerCall} pacotes por chamada.");

        var removed = new List<string>();
        var skipped = new List<string>();
        var failed = new List<string>();

        foreach (var name in packageNames)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!IsValidPackageName(name))
            {
                failed.Add(name ?? string.Empty);
                continue;
            }

            if (AppxAllowlist.IsProtected(name))
            {
                skipped.Add(name);
                continue;
            }

            var run = await _processRunner.RunAsync(
                    new ProcessRunOptions(
                        _powerShellPath,
                        ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", BuildCommand(scope, name)],
                        Timeout: CommandTimeout),
                    cancellationToken)
                .ConfigureAwait(false);

            if (run.TimedOut || run.ExitCode != 0)
                failed.Add(name);
            else
                removed.Add(name);
        }

        return OperationResults.Ok(new AppxCleanupReport(removed, skipped, failed),
            $"Removidos: {removed.Count}; protegidos/ignorados: {skipped.Count}; falhas: {failed.Count}.");
    }

    internal static string BuildCommand(AppxRemovalScope scope, string packageName) => scope switch
    {
        AppxRemovalScope.Provisioned => $"Remove-AppxProvisionedPackage -Online -PackageName '{packageName}' -ErrorAction Stop | Out-Null",
        AppxRemovalScope.CurrentUser => $"Remove-AppxPackage -Package '{packageName}' -ErrorAction Stop",
        _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, "Escopo de remoção Appx desconhecido.")
    };

    /// <summary>Appx full names use only letters, digits, '.', '_' and '-'.</summary>
    internal static bool IsValidPackageName(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 200)
            return false;

        foreach (var c in name)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'))
                return false;
        }

        return true;
    }
}
