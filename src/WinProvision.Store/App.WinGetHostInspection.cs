#if DEBUG
using System.Text.Json;
using WinProvision.Store.Services;
using WinProvision.Adapters.WinGet.Com;
using WinProvision.WinGet.Host;
using WinProvision.Packages.Contracts;

namespace WinProvision.Store;

public partial class App
{
    private async Task InspectWinGetInstallersAsync(string input, string output)
    {
        try
        {
            var requests = JsonSerializer.Deserialize(await File.ReadAllBytesAsync(input),
                PackageJsonContext.Default.PackageExecutionRequestArray);
            if (requests is null || requests.Any(request => request is not
                { RegistrationKey: "com", Operation: { Operation: PackageOperation.Show, Action: "installer" } }))
                throw new InvalidDataException("O diagnóstico aceita somente consultas de instalador.");

            using var writer = new StreamWriter(output);
            bool compatible = WindowsCompatibility.Verify(out int error);
            await writer.WriteLineAsync($"WINPROVISION_HOST pid={Environment.ProcessId} verifyVersionInfo={compatible} win32={error}");
            if (compatible)
            {
                var adapter = new WinGetInProcessComApiAdapter();
                foreach (var request in requests)
                {
                    var query = request.Operation;
                    var result = await adapter.InvokeAsync(new(query.Operation, PackageId: query.PackageId, Source: query.Source,
                        Version: query.Version, Options: query.Options, Action: query.Action), null, CancellationToken.None);
                    await writer.WriteLineAsync(request.CorrelationId + " " +
                        JsonSerializer.Serialize(result, PackageJsonContext.Default.PackageApiResult));
                }
            }
        }
        catch (Exception ex) { WinProvisionLog.Warning(ex, "WinGet.HostInspection"); }
        finally { Exit(); }
    }
}
#endif
