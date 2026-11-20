using WinProvision.Packages.Contracts;
using Xunit;

namespace WinProvision.Packages.Contracts.Tests;

public sealed class ContractTests
{
    [Fact]
    public void Unknown_result_preserves_raw_code()
    {
        var code = new RawResultCode("synthetic-domain", long.MinValue);
        var result = new PackageOperationResult(PackageResultCategory.Unknown, code);

        Assert.Equal(code, result.RawCode);
        Assert.Equal(PackageResultCategory.Unknown, result.Category);
    }

    [Fact]
    public void Request_round_trips_through_source_generated_json_metadata()
    {
        var request = new PackageOperationRequest(PackageOperation.Install,
            PackageId: "pkg.synthetic.example", Options: [new("scope", "user")]);
        var json = System.Text.Json.JsonSerializer.Serialize(request, PackageJsonContext.Default.PackageOperationRequest);
        var copy = System.Text.Json.JsonSerializer.Deserialize(json, PackageJsonContext.Default.PackageOperationRequest);

        Assert.Equal(request.Operation, copy?.Operation);
        Assert.Equal(request.PackageId, copy?.PackageId);
        Assert.Equal(request.Options?.Single(), copy?.Options?.Single());
    }
}
