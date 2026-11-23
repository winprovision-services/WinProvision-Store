using WinProvision.Core.Models;
using WinProvision.Core.Services;
using Xunit;

namespace WinProvision.Core.Tests;

public class WingetCatalogVerificationTests
{
    [Theory]
    [InlineData(false, false, true, "2.0", "", "2.0.0.0", OperationVerificationStatus.Confirmed)]
    [InlineData(false, false, true, null, "", "", OperationVerificationStatus.Divergent)]
    [InlineData(false, true, true, "2.0", "1.0", "1.0", OperationVerificationStatus.Divergent)]
    [InlineData(false, true, false, "2.0", "1.0", "2.0", OperationVerificationStatus.Divergent)]
    [InlineData(false, true, false, "2.0", "2.0", "2.0", OperationVerificationStatus.NotChecked)]
    [InlineData(false, true, true, "2.0", "1.0", null, OperationVerificationStatus.Unconfirmed)]
    [InlineData(true, false, true, null, "1.0", "", OperationVerificationStatus.Confirmed)]
    [InlineData(true, false, true, null, "1.0", "1.0", OperationVerificationStatus.Divergent)]
    [InlineData(true, false, false, null, "1.0", "", OperationVerificationStatus.Divergent)]
    public void Compares_engine_result_and_fresh_inventory(bool uninstall, bool upgrade, bool success,
        string? target, string? before, string? after, OperationVerificationStatus expected) =>
        Assert.Equal(expected, WingetCatalogVerification.Evaluate(uninstall, upgrade, success, target, before, after));
}
