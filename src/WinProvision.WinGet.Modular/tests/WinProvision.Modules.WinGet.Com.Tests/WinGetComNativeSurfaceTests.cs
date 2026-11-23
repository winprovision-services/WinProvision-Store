using WinProvision.Adapters.WinGet.Com;
using WinProvision.Modules.WinGet.Com;
using WinProvision.Packages.Contracts;
using Xunit;

namespace WinProvision.Modules.WinGet.Com.Tests;

public sealed class WinGetComNativeSurfaceTests
{
    private static readonly PackageModuleDescriptor Descriptor = new WinGetComModule(new WinGetInProcessComApiAdapter()).Descriptor;
    private static readonly string[][] Inventory = File.ReadAllLines(
        Path.Combine(AppContext.BaseDirectory, "WinGetComNativeSurface.v1.29.380.txt"))
        .Select(line => line.Split('|')).ToArray();

    public static IEnumerable<object[]> NativeTypes() =>
        Inventory.Select(row => row[0]).Distinct(StringComparer.Ordinal).Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(NativeTypes))]
    public void Native_members_match_pinned_idl_by_declaring_type(string declaringType)
    {
        string[] expected = Inventory.Where(row => row[0] == declaringType)
            .Select(row => string.Join('|', row)).Order(StringComparer.Ordinal).ToArray();
        string[] actual = Descriptor.NativeMembers.Where(member => member.DeclaringType == declaringType)
            .Select(member => string.Join('|', member.DeclaringType, member.Kind, member.Signature,
                member.ValueType, string.Join(',', member.ReturnEnums),
                member.DocumentationUri.Replace("https://github.com/microsoft/winget-cli/blob/v1.29.380/", string.Empty)))
            .Order(StringComparer.Ordinal).ToArray();

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Native_member_inventory_is_total_and_has_no_extra_types()
    {
        Assert.Equal(4, Descriptor.NativeMembers.Count(member => member.Kind == PackageNativeMemberKind.Event));
        Assert.Equal(246, Descriptor.NativeMembers.Count(member => member.Kind == PackageNativeMemberKind.ReadProperty));
        Assert.Equal(6, Descriptor.NativeMembers.Count(member => member.Kind == PackageNativeMemberKind.Overload));
        Assert.Equal(Inventory.Select(row => row[0]).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal),
            Descriptor.NativeMembers.Select(member => member.DeclaringType).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("CatalogPackage", "CheckInstalledStatus()", "installed-status-sync", null)]
    [InlineData("CatalogPackage", "CheckInstalledStatus(InstalledStatusType checkTypes)", "installed-status-sync", "check-type")]
    [InlineData("CatalogPackage", "CheckInstalledStatusAsync()", "installed-status", null)]
    [InlineData("CatalogPackage", "CheckInstalledStatusAsync(InstalledStatusType checkTypes)", "installed-status", "check-type")]
    [InlineData("PackageVersionInfo", "GetCatalogPackageMetadata()", "catalog-metadata", null)]
    [InlineData("PackageVersionInfo", "GetCatalogPackageMetadata(String preferredLocale)", "catalog-metadata", "preferred-locale")]
    public void Overload_routes_to_an_action_with_the_expected_parameter(string declaringType, string signature,
        string actionName, string? parameter)
    {
        PackageNativeMemberDescriptor member = Assert.Single(Descriptor.NativeMembers,
            item => item.DeclaringType == declaringType && item.Signature == signature);
        Assert.Equal(PackageNativeMemberKind.Overload, member.Kind);
        Assert.Equal(PackageOperation.Show, member.Operation);
        Assert.Equal(actionName, member.Action);
        Assert.Equal(parameter, member.ParameterOption);
        PackageActionDescriptor action = Assert.Single(Descriptor.Operations.Single(operation => operation.Operation == member.Operation).Actions!,
            item => item.Name == member.Action);
        Assert.Empty(action.RequiredOptions);
        if (parameter is not null)
            Assert.Contains(action.Options, option => option.Name == parameter && option.TakesValue);
    }
}
