using WinProvision.WinGet.Host;
using System.Security.Principal;
using System.Text.Json;
using WinProvision.Adapters.WinGet.Com;
using WinProvision.Modules.WinGet.Com;
using WinProvision.Packages.Contracts;

internal static class Program
{
    [MTAThread]
    private static async Task<int> Main(string[] args)
    {
        using var identity = WindowsIdentity.GetCurrent();
        bool? elevated = WindowsCompatibility.ReadTokenElevation(identity.AccessToken);
        bool compatible = WindowsCompatibility.Verify(out int compatibilityError);
        Console.WriteLine($"WINPROVISION_HOST pid={Environment.ProcessId} tokenElevation={(elevated is { } token ? token ? "1" : "0" : "unknown")} verifyVersionInfo={compatible} win32={compatibilityError}");
        if (args is ["--host-diagnostics"]) return compatible ? 0 : 6;
        if (elevated != true || !new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            return 5;

        bool probe = args is ["--probe"];
        bool batch = args is ["--probe-installers", _];
        PackageExecutionRequest[]? requests = args switch
        {
            ["--probe"] => [new(Guid.Empty, "com", new(PackageOperation.Search, Query: "Microsoft", ResultLimit: 1))],
            ["--probe-installers", var path] => JsonSerializer.Deserialize(
                await File.ReadAllBytesAsync(path), PackageJsonContext.Default.PackageExecutionRequestArray),
            [var payload] when JsonSerializer.Deserialize(Convert.FromBase64String(payload),
                PackageJsonContext.Default.PackageExecutionRequest) is { } request => [request],
            _ => null
        };
        if (requests is null || requests.Length == 0 || requests.Any(request => request is not { RegistrationKey: "com" }
            || (batch ? request.Operation is not { Operation: PackageOperation.Show, Action: "installer" }
                : !probe && request.Operation.Operation is not (PackageOperation.Install or PackageOperation.Upgrade or PackageOperation.Uninstall))))
            return 2;

        var module = new WinGetComModule(new Adapter());
        foreach (PackageExecutionRequest request in requests)
        {
            PackageOperationResult result = compatible
                ? await module.ExecuteAsync(request.Operation, new WorkerProgress(request.CorrelationId), CancellationToken.None)
                : new(PackageResultCategory.EngineFailure,
                    new(RawResultDomain.HResult, compatibilityError == 0 ? 0x80004005u : 0x80070000u | (uint)(compatibilityError & 0xFFFF),
                        "WinGetHostWindowsCompatibility"),
                    StandardError: "VerifyVersionInfoW(10.0.18362) falhou no host COM.",
                    OperationStarted: PackageOperationStarted.No);
            Console.WriteLine("WINPROVISION_RESULT " + JsonSerializer.Serialize(new PackageExecutionResponse(request.CorrelationId, result,
                Environment.ProcessId, elevated, compatible, compatibilityError),
                PackageJsonContext.Default.PackageExecutionResponse));
            if (probe && (result.Category != PackageResultCategory.Success
                || result.StructuredData is not { ValueKind: JsonValueKind.Array } matches || matches.GetArrayLength() == 0))
                return 3;
        }

        return 0;
    }

    private sealed class WorkerProgress(Guid correlationId) : IProgress<PackageProgress>
    {
        public void Report(PackageProgress progress) =>
            Console.WriteLine("WINPROVISION_PROGRESS " + JsonSerializer.Serialize(
                new PackageExecutionProgress(correlationId, progress), PackageJsonContext.Default.PackageExecutionProgress));
    }

    private sealed class Adapter() : WinGetComApiAdapterBase(new WinGetManualComActivator());
}
