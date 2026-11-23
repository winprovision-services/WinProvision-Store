using WinProvision.Packages.Contracts;

namespace WinProvision.Modules.WinGet.Com;

internal static class WinGetComCatalogFailures
{
    // Evidence for these WinGet v1.29.380 codes is recorded in docs/winget-causas-v1.29.380.json.
    public static PackageResultCategory? Classify(PackageOperation operation, int hresult) =>
        unchecked((uint)hresult) switch
        {
            0x8A150114 or 0x8A15002B or 0x8A150050 or 0x8A15004F when operation == PackageOperation.Upgrade
                => PackageResultCategory.NoApplicableUpgrade,
            0x8A150068 or 0x8A15001B => PackageResultCategory.PolicyBlocked,
            0x8A150061 or 0x8A150054 => PackageResultCategory.AlreadyInstalled,
            0x8A150010 => PackageResultCategory.NoApplicableInstaller,
            0x8A150056 => PackageResultCategory.PrivilegeContextProhibited,
            0x8A150019 when operation is PackageOperation.Install or PackageOperation.Upgrade => PackageResultCategory.PrivilegeInsufficient,
            0x8A150016 => PackageResultCategory.AmbiguousMatch,
            0x8A150041 or 0x8A150046 => PackageResultCategory.AgreementRequired,
            0x8A150011 => PackageResultCategory.IntegrityFailure,
            0x8A150110 or 0x8A150104 or 0x8A150101 or 0x8A150111 or 0x8A150057 or 0x8A15002F or 0x8A150030
                => PackageResultCategory.InstallerFailure,
            0x8A15010A or 0x8A150109 => PackageResultCategory.RebootRequired,
            0x8A15004B => PackageResultCategory.CatalogOrSourceFailure,
            0x8A150017 => PackageResultCategory.PackageNotFound,
            _ => null
        };
}
