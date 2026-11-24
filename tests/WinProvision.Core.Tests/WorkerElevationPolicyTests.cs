using System.Text.Json;
using WinProvision.Core.Models;
using WinProvision.Core.Services;
using WinProvision.Elevation;
using WinProvision.Packages.Contracts;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class WorkerElevationPolicyTests
{
    public static IEnumerable<object?[]> ArgumentCases()
    {
        using Stream stream = typeof(WorkerElevationPolicyTests).Assembly
            .GetManifestResourceStream("WinProvision.Core.Tests.WorkerElevationArguments.json")!;
        using var fixture = JsonDocument.Parse(stream);
        foreach (var row in fixture.RootElement.EnumerateArray())
        {
            var arguments = row.GetProperty("Arguments").EnumerateArray().Select(item => item.GetString()!).ToList();
            if (row.TryGetProperty("Operation", out var code))
            {
                var options = row.GetProperty("Options").EnumerateArray()
                    .Select(item => new PackageOption(item.GetProperty("Name").GetString()!, item.GetProperty("Value").GetString()!))
                    .ToArray();
                var envelope = new PackageExecutionRequest(Guid.Empty, "com", new((PackageOperation)code.GetInt32(), Options: options));
                arguments.Add(Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(
                    envelope, PackageJsonContext.Default.PackageExecutionRequest)));
            }
            yield return [arguments.ToArray(), row.GetProperty("Reason").GetString()];
        }
    }

    [Theory]
    [MemberData(nameof(ArgumentCases))]
    public async Task ValidatesWorkerArgumentsBeforeDispatch(string[] arguments, string? rejection)
    {
        var policy = CreatePolicy(command => ApplicationElevationProfile.ValidateWorkerArguments(command.Arguments));
        var dispatch = new ProbeDispatch();
        var runner = new ElevationRunner(policy, dispatch, dispatch, () => false);
        var command = new ElevatedCommand(Environment.ProcessPath!, arguments, ElevationCategory.PackageManager);

        ElevationResult result = await runner.RunAsync(command);

        Assert.Equal(rejection is null ? ElevationStatus.Success : ElevationStatus.Rejected, result.Status);
        Assert.Equal(rejection is null ? 0 : 1625, result.ExitCode);
        Assert.Equal(rejection, result.Error);
        Assert.Equal(rejection is null ? 1 : 0, dispatch.Calls);
    }

    [Fact]
    public async Task RejectsUnexpectedCallerBeforeDispatch()
    {
        string executable = Environment.ProcessPath!;
        Assert.True(ElevationCallerIdentity.IsExpected(new[] { Path.GetDirectoryName(executable)! }));
        var policy = CreatePolicy(_ => ElevationCallerIdentity.IsExpected(new[] { Path.GetTempPath() + Guid.NewGuid() })
            ? null : "unexpected-caller");
        var dispatch = new ProbeDispatch();
        var runner = new ElevationRunner(policy, dispatch, dispatch);
        var command = new ElevatedCommand(executable, Array.Empty<string>(), ElevationCategory.PackageManager);

        ElevationResult result = await runner.RunAsync(command);

        Assert.Equal(ElevationStatus.Rejected, result.Status);
        Assert.Equal(1625, result.ExitCode);
        Assert.Equal("unexpected-caller", result.Error);
        Assert.Equal(0, dispatch.Calls);
    }

    [Fact]
    public void StoreClassifiesPolicyBlockBeforeLaunchAsCanceled()
    {
        var item = new OperationItem("Caso local", OperationKind.Install);
        var block = new WingetExecutionResult { ExitCode = 1625, FailureReason = WingetFailureReason.BlockedByPolicy };
        Assert.True(OperationRunner.IsCanceledResult(item, block));

        block.InstallerStarted = true;
        Assert.False(OperationRunner.IsCanceledResult(item, block));
    }

    private static ElevationPathPolicy CreatePolicy(Func<ElevatedCommand, string?> validate) =>
        new(_ => { }, ElevationPolicyMode.Enforce, _ => new ElevationPathRule(
            new[] { Path.GetDirectoryName(Environment.ProcessPath!)! }, true, "within-approved-root", "outside-approved-roots"), validate);

    private sealed class ProbeDispatch : IElevatedRunner
    {
        public int Calls { get; private set; }

        public Task<ElevationResult> RunAsync(ElevatedCommand command, IProgress<string>? progress, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new ElevationResult(ElevationStatus.Success, 0, "", ""));
        }
    }
}
