using WinProvision.Packages.Contracts;

namespace WinProvision.Orchestration.Packages.Translation;

public enum PackageDecision { Completed, RequestPrivilege, Cancelled, Report }

public static class PackageResultTranslator
{
    [ExhaustiveDecisionTable(typeof(PackageResultCategory))]
    public static (PackageDecision Decision, PackageMessageKey MessageKey) Translate(PackageResultCategory category) => category switch
    {
        PackageResultCategory.Success => (PackageDecision.Completed, PackageMessageKey.Success),
        PackageResultCategory.PrivilegeInsufficient => (PackageDecision.RequestPrivilege, PackageMessageKey.PrivilegeInsufficient),
        PackageResultCategory.PrivilegeContextProhibited => (PackageDecision.Report, PackageMessageKey.PrivilegeContextProhibited),
        PackageResultCategory.Cancelled => (PackageDecision.Cancelled, PackageMessageKey.Cancelled),
        PackageResultCategory.AlreadyInstalled or PackageResultCategory.NotInstalled
            or PackageResultCategory.NothingApplicable or PackageResultCategory.UnsupportedOption
            or PackageResultCategory.InvalidRequest or PackageResultCategory.AmbiguousMatch
            or PackageResultCategory.PackageNotFound or PackageResultCategory.CatalogOrSourceFailure
            or PackageResultCategory.NetworkFailure or PackageResultCategory.DownloadFailure
            or PackageResultCategory.IntegrityFailure or PackageResultCategory.ManifestFailure
            or PackageResultCategory.PolicyBlocked or PackageResultCategory.AgreementRequired
            or PackageResultCategory.AuthenticationRequired
            or PackageResultCategory.NoApplicableInstaller or PackageResultCategory.NoApplicableUpgrade
            or PackageResultCategory.InstallerFailure or PackageResultCategory.RebootRequired
            or PackageResultCategory.EngineFailure or PackageResultCategory.InternalFailure
            or PackageResultCategory.Unknown => (PackageDecision.Report, PackageMessageKey.OperationResult),
        _ => throw new ArgumentOutOfRangeException(nameof(category))
    };
}
