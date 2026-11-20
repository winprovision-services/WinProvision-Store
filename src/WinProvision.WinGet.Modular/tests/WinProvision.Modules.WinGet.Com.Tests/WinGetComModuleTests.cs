using WinProvision.Modules.WinGet.Com;
using WinProvision.Packages.Contracts;
using Xunit;

namespace WinProvision.Modules.WinGet.Com.Tests;

public sealed class WinGetComModuleTests
{
    [Theory]
    [InlineData("Ok", PackageResultCategory.Success)]
    [InlineData("BlockedByPolicy", PackageResultCategory.PolicyBlocked)]
    [InlineData("CatalogError", PackageResultCategory.CatalogOrSourceFailure)]
    [InlineData("DownloadError", PackageResultCategory.DownloadFailure)]
    [InlineData("InstallError", PackageResultCategory.InstallerFailure)]
    [InlineData("ManifestError", PackageResultCategory.ManifestFailure)]
    [InlineData("InvalidOptions", PackageResultCategory.InvalidRequest)]
    [InlineData("NoApplicableInstallers", PackageResultCategory.NoApplicableInstaller)]
    [InlineData("NoApplicableUpgrade", PackageResultCategory.NoApplicableUpgrade)]
    [InlineData("PackageAgreementsNotAccepted", PackageResultCategory.AgreementRequired)]
    [InlineData("AuthenticationError", PackageResultCategory.AuthenticationRequired)]
    [InlineData("AccessDenied", PackageResultCategory.PrivilegeInsufficient)]
    [InlineData("InternalError", PackageResultCategory.InternalFailure)]
    [InlineData("NewStatusFromFuture", PackageResultCategory.Unknown)]
    public async Task Status_is_categorized_and_raw_value_is_preserved(string status, PackageResultCategory expected)
    {
        var api = new FakeApi(new PackageApiResult(48, status, unchecked((int)0x80004005)));
        var module = new WinGetComModule(api);

        PackageOperationResult result = await module.ExecuteAsync(
            new PackageOperationRequest(PackageOperation.Install, PackageId: "pkg.synthetic.example"), null,
            CancellationToken.None);

        Assert.Equal(expected, result.Category);
        Assert.Equal(48, result.RawCode?.Value);
        Assert.Equal(status, result.RawCode?.Symbol);
        Assert.Contains("HRESULT", result.StandardError);
        Assert.Equal(PackageOperation.Install, api.Request?.Operation);
    }

    [Fact]
    public async Task Undeclared_operation_is_not_sent_to_the_api()
    {
        var api = new FakeApi(new PackageApiResult(0, "Ok", 0));
        var module = new WinGetComModule(api);

        PackageOperationResult result = await module.ExecuteAsync(
            new PackageOperationRequest(PackageOperation.Export), null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.UnsupportedOption, result.Category);
        Assert.Null(api.Request);
    }

    private sealed class FakeApi(PackageApiResult result) : IPackageApiPort
    {
        public PackageApiRequest? Request { get; private set; }
        public ValueTask<PackageApiResult> InvokeAsync(PackageApiRequest request,
            IProgress<PackageProgress>? progress, CancellationToken cancellationToken)
        {
            Request = request;
            return ValueTask.FromResult(result);
        }
    }
}
