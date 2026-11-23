using WinProvision.Packages.Contracts;
using Xunit;

namespace WinProvision.Packages.Contracts.Tests;

public sealed class ContractTests
{
    [Fact]
    public void Unknown_result_preserves_raw_code()
    {
        var code = new RawResultCode(RawResultDomain.Synthetic, long.MinValue);
        var result = new PackageOperationResult(PackageResultCategory.Unknown, code);

        Assert.Equal(code, result.RawCode);
        Assert.Equal(PackageResultCategory.Unknown, result.Category);
    }

    [Fact]
    public void Request_round_trips_through_source_generated_json_metadata()
    {
        var request = new PackageOperationRequest(PackageOperation.Install,
            PackageId: Guid.NewGuid().ToString(), Options: [new("scope", "user")],
            EngineTarget: new(new Version(3, 2, 1)));
        var json = System.Text.Json.JsonSerializer.Serialize(request, PackageJsonContext.Default.PackageOperationRequest);
        var copy = System.Text.Json.JsonSerializer.Deserialize(json, PackageJsonContext.Default.PackageOperationRequest);

        Assert.Equal(request.Operation, copy?.Operation);
        Assert.Equal(request.EngineTarget, copy?.EngineTarget);
        Assert.Equal(request.PackageId, copy?.PackageId);
        Assert.Equal(request.Options?.Single(), copy?.Options?.Single());
    }

    [Fact]
    public void Execution_protocol_and_installer_descriptor_round_trip_without_reflection()
    {
        var operation = new PackageOperationRequest(PackageOperation.Install, PackageId: "pkg.synthetic.example");
        var progress = new PackageProgress(PackageOperation.Install, PackageProgressPhase.Download, 2, 4, 50);
        var result = new PackageOperationResult(PackageResultCategory.EngineFailure,
            OperationStarted: PackageOperationStarted.No);
        var installer = new PackageInstallerDescriptor("1.synthetic", PackageScopeKind.User,
            PackagePrivilegeRequirement.RequiresElevation);
        Guid id = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var requestEnvelope = new PackageExecutionRequest(id, "packages.synthetic.module", operation);
        var progressEnvelope = new PackageExecutionProgress(id, progress);
        var responseEnvelope = new PackageExecutionResponse(id, result, 123, true);
        var cancellation = new PackageExecutionCancellation(id);

        Assert.Equal(requestEnvelope, RoundTrip(requestEnvelope, PackageJsonContext.Default.PackageExecutionRequest));
        Assert.Equal(progressEnvelope, RoundTrip(progressEnvelope, PackageJsonContext.Default.PackageExecutionProgress));
        Assert.Equal(responseEnvelope, RoundTrip(responseEnvelope, PackageJsonContext.Default.PackageExecutionResponse));
        Assert.Equal(cancellation, RoundTrip(cancellation, PackageJsonContext.Default.PackageExecutionCancellation));
        Assert.Equal(installer, RoundTrip(installer, PackageJsonContext.Default.PackageInstallerDescriptor));
    }

    private static T RoundTrip<T>(T value, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
    {
        byte[] json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(value, typeInfo);
        return System.Text.Json.JsonSerializer.Deserialize(json, typeInfo)!;
    }
}
