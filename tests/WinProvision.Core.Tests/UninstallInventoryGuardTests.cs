using System.Text.Json;
using WinProvision.Store.Services;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class UninstallInventoryGuardTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var stream = typeof(UninstallInventoryGuardTests).Assembly.GetManifestResourceStream("UninstallInventoryGuardTests.cases.json")!;
        using var document = JsonDocument.Parse(stream);
        foreach (var row in document.RootElement.EnumerateArray())
            yield return [row.GetProperty("id").GetString()!, row.GetProperty("listed").GetBoolean(),
                row.GetProperty("output").GetString()!, row.GetProperty("code").GetString()!];
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void RefusesRemovalUnlessInventoryEstablishesExactlyOneRecord(string id, bool listed, string output, string code)
    {
        Assert.Equal(code, unchecked((uint)UninstallInventoryGuard.Check(id, listed, output)).ToString("X8"));
    }
}
