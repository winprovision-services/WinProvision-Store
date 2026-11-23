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
        bool elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        if (!elevated) return 5;

        bool probe = args is ["--probe"];
        PackageExecutionRequest? request;
        if (probe)
            request = new(Guid.Empty, "com", new(PackageOperation.Search, Query: "Microsoft", ResultLimit: 1));
        else if (args is [var payload])
            request = JsonSerializer.Deserialize(Convert.FromBase64String(payload), PackageJsonContext.Default.PackageExecutionRequest);
        else
            return 2;

        if (request is not { RegistrationKey: "com" }
            || (!probe && request.Operation.Operation is not (PackageOperation.Install or PackageOperation.Upgrade or PackageOperation.Uninstall)))
            return 2;
        var module = new WinGetComModule(new Adapter());
        PackageOperationResult result = await module.ExecuteAsync(request.Operation, new WorkerProgress(request.CorrelationId), CancellationToken.None);
        Console.WriteLine("WINPROVISION_RESULT " + JsonSerializer.Serialize(new PackageExecutionResponse(request.CorrelationId, result,
            Environment.ProcessId, elevated),
            PackageJsonContext.Default.PackageExecutionResponse));
        return probe && (result.Category != PackageResultCategory.Success
            || result.StructuredData is not { ValueKind: JsonValueKind.Array } matches || matches.GetArrayLength() == 0) ? 3 : 0;
    }

    private sealed class WorkerProgress(Guid correlationId) : IProgress<PackageProgress>
    {
        public void Report(PackageProgress progress) =>
            Console.WriteLine("WINPROVISION_PROGRESS " + JsonSerializer.Serialize(
                new PackageExecutionProgress(correlationId, progress), PackageJsonContext.Default.PackageExecutionProgress));
    }

    private sealed class Adapter() : WinGetComApiAdapterBase(new WinGetManualComActivator());
}
