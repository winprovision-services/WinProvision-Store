using WinProvision.Packages.Contracts;

namespace WinProvision.Orchestration.Packages.Privilege;

internal enum PackageExecutionPrivilege { Normal, Required, Prohibited, Undetermined }

internal static class PackagePrivilegeDecision
{
    [ExhaustiveDecisionTable(typeof(PackagePrivilegeRequirement))]
    public static PackageExecutionPrivilege Resolve(PackagePrivilegeRequirement requirement) => requirement switch
    {
        PackagePrivilegeRequirement.RequiresElevation => PackageExecutionPrivilege.Required,
        PackagePrivilegeRequirement.MustNotBeElevated => PackageExecutionPrivilege.Prohibited,
        PackagePrivilegeRequirement.DoesNotRequireElevation or PackagePrivilegeRequirement.ElevatesSelf =>
            PackageExecutionPrivilege.Normal,
        PackagePrivilegeRequirement.DependsOnRequest or PackagePrivilegeRequirement.Unknown =>
            PackageExecutionPrivilege.Undetermined,
        _ => PackageExecutionPrivilege.Prohibited
    };
}
