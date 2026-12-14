using System.Text.Json;
using WinProvision.Cli.Output;
using WinProvision.Cli.Runtime;
using WinProvision.Contracts.Operations;
using Xunit;

namespace WinProvision.Cli.Tests;

public sealed class OutputTests
{
    [Fact]
    public void MapsOperationStatusToExitCodes()
    {
        Assert.Equal(ExitCodes.Success, ExitCodes.From(OperationResult.Ok()));
        Assert.Equal(ExitCodes.RebootRequired, ExitCodes.From(OperationResult.RebootRequired()));
        Assert.Equal(ExitCodes.Failure, ExitCodes.From(OperationResult.Fail(OperationErrorCode.Unknown, "x")));
        Assert.Equal(ExitCodes.Usage, ExitCodes.From(OperationResult.Fail(OperationErrorCode.InvalidArgument, "x")));
        Assert.Equal(ExitCodes.AccessDenied, ExitCodes.From(OperationResult.ElevationRequired("x")));
        Assert.Equal(ExitCodes.Cancelled, ExitCodes.From(OperationResult.CancelledResult()));
    }

    [Fact]
    public void CombinePrefersFailureOverRebootOverSuccess()
    {
        Assert.Equal(ExitCodes.Success, ExitCodes.Combine(ExitCodes.Success, ExitCodes.Success));
        Assert.Equal(ExitCodes.RebootRequired, ExitCodes.Combine(ExitCodes.Success, ExitCodes.RebootRequired));
        Assert.Equal(ExitCodes.Failure, ExitCodes.Combine(ExitCodes.RebootRequired, ExitCodes.Failure));
        Assert.Equal(ExitCodes.Cancelled, ExitCodes.Combine(ExitCodes.AccessDenied, ExitCodes.Cancelled));
    }

    [Theory]
    [InlineData("0x8A150014", 0x8A150014u, "NoApplicationsFound")]
    [InlineData("3010", 3010u, "ERROR_SUCCESS_REBOOT_REQUIRED")]
    [InlineData("0X8a150017", 0x8A150017u, "NoManifestFound")]
    public void ErrorCatalogTranslatesKnownCodes(string raw, uint expected, string name)
    {
        Assert.True(ErrorCodeCatalog.TryParse(raw, out var value));
        Assert.Equal(expected, value);
        Assert.Contains(name, ErrorCodeCatalog.Find(value)!.Name);
    }

    [Fact]
    public void ErrorCatalogRejectsGarbageAndReturnsNullForUnknown()
    {
        Assert.False(ErrorCodeCatalog.TryParse("xyz", out _));
        Assert.Null(ErrorCodeCatalog.Find(0x12345678u));
    }

    [Fact]
    public void EnvelopeSerializesCamelCaseAndOmitsNulls()
    {
        var envelope = new CliEnvelope(
            "search",
            ExitCodes.Success,
            "success",
            null,
            [new CliItem("package", "winget", "Git.Git", "Git", "2.45", null, null, null)],
            []);

        var json = JsonSerializer.Serialize(envelope, CliJsonContext.Default.CliEnvelope);

        Assert.Contains("\"command\":\"search\"", json);
        Assert.Contains("\"exitCode\":0", json);
        Assert.Contains("\"provider\":\"winget\"", json);
        Assert.DoesNotContain("\"message\"", json);
        Assert.DoesNotContain("\"available\"", json);
    }

    [Fact]
    public void EnvelopeRoundTripsThroughSourceGeneratedContext()
    {
        var envelope = new CliEnvelope(
            "install",
            ExitCodes.Failure,
            "failed",
            null,
            [],
            [new CliFailure("winget/Git.Git", "ProviderUnavailable", "indisponível")]);

        var json = JsonSerializer.Serialize(envelope, CliJsonContext.Default.CliEnvelope);
        var back = JsonSerializer.Deserialize(json, CliJsonContext.Default.CliEnvelope);

        Assert.NotNull(back);
        Assert.Equal(ExitCodes.Failure, back!.ExitCode);
        Assert.Equal("ProviderUnavailable", Assert.Single(back.Failures).ErrorCode);
    }

    [Fact]
    public void RendererWritesPackageTableWithHeader()
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var envelope = new CliEnvelope(
            "list",
            ExitCodes.Success,
            "success",
            null,
            [new CliItem("package", "winget", "Git.Git", "Git", "2.45.0", "2.46.0", null, null)],
            []);

        CliConsoleRenderer.Write(output, error, envelope);

        var text = output.ToString();
        Assert.StartsWith("Provedor", text);
        Assert.Contains("Git.Git", text);
        Assert.Equal(string.Empty, error.ToString());
    }
}
