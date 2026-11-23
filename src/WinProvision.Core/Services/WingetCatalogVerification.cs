using WinProvision.Core.Models;

namespace WinProvision.Core.Services;

public static class WingetCatalogVerification
{
    // Null means the query could not establish a state. Empty means the identity was absent.
    public static OperationVerificationStatus Evaluate(bool uninstall, bool upgrade, bool engineSucceeded,
        string? target, string? before, string? after)
    {
        if (after is null || (after.Equals("Unknown", StringComparison.OrdinalIgnoreCase)
            && (!string.IsNullOrWhiteSpace(target) || upgrade)))
            return engineSucceeded ? OperationVerificationStatus.Unconfirmed : OperationVerificationStatus.NotChecked;

        bool matchesTarget = uninstall ? after.Length == 0
            : after.Length != 0 && (string.IsNullOrWhiteSpace(target)
                ? !upgrade || (before is { Length: > 0 } && !SameVersion(before, after))
                : SameVersion(target, after));

        if (engineSucceeded)
        {
            if (upgrade && string.IsNullOrWhiteSpace(target) && string.IsNullOrEmpty(before) && after.Length > 0)
                return OperationVerificationStatus.Unconfirmed;
            return matchesTarget ? OperationVerificationStatus.Confirmed : OperationVerificationStatus.Divergent;
        }

        bool changedToTarget = before is not null && !SameVersion(before, after) && matchesTarget;
        return changedToTarget ? OperationVerificationStatus.Divergent : OperationVerificationStatus.NotChecked;
    }

    private static bool SameVersion(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase)
        || (Version.TryParse(left, out Version? a) && Version.TryParse(right, out Version? b)
            && a.Major == b.Major && a.Minor == b.Minor
            && Math.Max(a.Build, 0) == Math.Max(b.Build, 0)
            && Math.Max(a.Revision, 0) == Math.Max(b.Revision, 0));
}
