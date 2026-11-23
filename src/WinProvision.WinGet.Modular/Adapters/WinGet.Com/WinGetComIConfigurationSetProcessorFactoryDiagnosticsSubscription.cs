using Microsoft.Management.Configuration;
using Windows.Foundation;

namespace WinProvision.Adapters.WinGet.Com;

/// <summary>Subscribes to IConfigurationSetProcessorFactory.Diagnostics on a caller-owned COM object.</summary>
/// <remarks>Dispose the returned subscription to remove the handler from the source.</remarks>
public static class WinGetComIConfigurationSetProcessorFactoryDiagnosticsSubscription
{
    public static IDisposable Subscribe(IConfigurationSetProcessorFactory source, System.EventHandler<IDiagnosticInformation> handler)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Subscribe(value => source.Diagnostics += value, value => source.Diagnostics -= value, handler);
    }

    internal static IDisposable Subscribe(Action<System.EventHandler<IDiagnosticInformation>> add,
        Action<System.EventHandler<IDiagnosticInformation>> remove, System.EventHandler<IDiagnosticInformation> handler) =>
        WinGetComEventSubscription.Subscribe(add, remove, handler);
}
