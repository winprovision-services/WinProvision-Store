using WinProvision.Core.Services;
using WinProvision.Packages.Contracts;

namespace WinProvision.Store.Services;

internal static class ModularWinGetInstallerFailure
{
    internal static WingetFailureReason Classify(PackageOperation operation, PackageResultCategory? category,
        int exitCode, int? installerCode)
    {
        if (category == PackageResultCategory.NoApplicableUpgrade)
            return WingetFailureReason.NoApplicableUpgrade;

        if (unchecked((uint)exitCode) == 0x8A150014)
            return operation is PackageOperation.Uninstall or PackageOperation.Upgrade
                ? WingetFailureReason.NoPackageFound : WingetFailureReason.PackageNotInCatalog;

        WingetFailureReason reason = InstallerExitCodes.Classify(exitCode);
        if (category == PackageResultCategory.InstallerFailure && reason == WingetFailureReason.ElevationProhibited)
            reason = WingetFailureReason.InstallError;
        if (category != PackageResultCategory.InstallerFailure
            || reason is not (WingetFailureReason.Unknown or WingetFailureReason.InstallError))
            return reason;

        if (installerCode is { } code)
        {
            WingetFailureReason installerReason = InstallerExitCodes.Classify(code);
            if (installerReason != WingetFailureReason.Unknown)
                return installerReason;
        }

        return reason == WingetFailureReason.Unknown ? WingetFailureReason.InstallError : reason;
    }
}
