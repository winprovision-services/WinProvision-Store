using Microsoft.Management.Configuration;
using Windows.Foundation;

namespace WinProvision.Adapters.WinGet.Com;

/// <summary>Subscribes to ConfigurationProcessor.Diagnostics on a caller-owned COM object.</summary>
/// <remarks>Dispose the returned subscription to remove the handler from the source.</remarks>
public static class WinGetComConfigurationProcessorDiagnosticsSubscription
{
    public static IDisposable Subscribe(ConfigurationProcessor source, System.EventHandler<IDiagnosticInformation> handler)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Subscribe(value => source.Diagnostics += value, value => source.Diagnostics -= value, handler);
    }

    internal static IDisposable Subscribe(Action<System.EventHandler<IDiagnosticInformation>> add,
        Action<System.EventHandler<IDiagnosticInformation>> remove, System.EventHandler<IDiagnosticInformation> handler) =>
        WinGetComEventSubscription.Subscribe(add, remove, handler);
}
