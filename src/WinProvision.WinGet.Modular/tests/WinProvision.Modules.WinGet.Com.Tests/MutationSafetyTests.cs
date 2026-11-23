using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Management.Deployment;
using WinProvision.Adapters.WinGet.Com;
using WinProvision.Packages.Contracts;
using WinProvision.WinGet.Host;
using Xunit;

namespace WinProvision.Modules.WinGet.Com.Tests;

public class MutationSafetyTests
{
    private static IEnumerable<JsonElement> Cases(string name)
    {
        using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "mutation-safety.json")));
        foreach (var row in data.RootElement.GetProperty(name).EnumerateArray()) yield return row.Clone();
    }

    public static IEnumerable<object[]> TargetCases() => Cases("targets").Select(row => new object[]
        { row[0].GetString()!, row[1].GetString()!, row[2].GetBoolean(), row[3].GetString()!, row[4].GetString()!, row[5].GetBoolean() });

    [Theory]
    [MemberData(nameof(TargetCases))]
    public void TargetRequiresCatalogIdVersionAndInstalledProductIdentity(string expectedId, string resolvedId,
        bool sameVersion, string code, string identity, bool expected)
    {
        Assert.Equal(expected, WinGetComApiAdapterBase.IsRequestedUninstallTarget(expectedId, resolvedId, sameVersion, code, identity));
    }

    public static IEnumerable<object[]> PortableCases() => Cases("portable").Select(row => new object[]
        { row[0].GetString()!, row[1].GetString()!, row[2].GetString()!, row[3].GetString()!, row[4].GetBoolean() });

    [Theory]
    [MemberData(nameof(PortableCases))]
    public void OnlyUnscopedPortableCanBePinned(string type, string nested, string scope, string elevation, bool expected)
    {
        Assert.Equal(expected, WinGetComApiAdapterBase.CanPinPortableToUser(Enum.Parse<PackageInstallerType>(type),
            Enum.Parse<PackageInstallerType>(nested), Enum.Parse<PackageInstallerScope>(scope), Enum.Parse<ElevationRequirement>(elevation)));
    }

    public static IEnumerable<object[]> RetryCases() => Cases("retry").Select(row => new object[]
        { Enum.Parse<PackageOperationStarted>(row[0].GetString()!), row[1].GetInt32() });

    [Theory]
    [MemberData(nameof(RetryCases))]
    public void DllInitRetryRequiresKnownNotStarted(PackageOperationStarted stage, int expectedAttempts)
    {
        int attempts = 0;
        Assert.Throws<COMException>(() => InProcBootstrap.LoadWithRetry<int>(() =>
        {
            attempts++;
            throw new COMException("Injected initialization failure", InProcBootstrap.DllInitializationFailed);
        }, stage == PackageOperationStarted.No));
        Assert.Equal(expectedAttempts, attempts);
    }

    public static IEnumerable<object[]> ReselectionCases() => Cases("portableReselection").Select(row => new object[]
        { row[0].GetBoolean(), Enum.Parse<PackageInstallScope>(row[1].GetString()!) });

    [Theory]
    [MemberData(nameof(ReselectionCases))]
    public void OnlySuccessfulPortableReselectionKeepsUserScope(bool selected, PackageInstallScope expected)
    {
        Assert.Equal(expected, WinGetComApiAdapterBase.ScopeAfterPortableReselection(selected));
    }

    public static IEnumerable<object[]> UninstallRoutingCases() => Cases("uninstallRouting").Select(row => new object[]
        { row[0].GetString()!, row[1].GetBoolean(), row[2].GetBoolean() });

    [Theory]
    [MemberData(nameof(UninstallRoutingCases))]
    public void DirectElevatedWorkerBypassesTheScopeDecision(string scope, bool historicallyElevated, bool expectedElevation)
    {
        // The ground-truth runner explicitly selected the elevated Worker without consulting this decision.
        Assert.True(historicallyElevated);
        var requirements = WinGetComApiAdapterBase.ResolveUninstallPrivilege(scope, "portable", false);
        Assert.Equal(expectedElevation, requirements.PrivilegeRequirement is PackagePrivilegeRequirement.Unknown
            or PackagePrivilegeRequirement.RequiresElevation);
    }
}
