using Microsoft.Management.Configuration;
using Windows.Foundation;

namespace WinProvision.Adapters.WinGet.Com;

/// <summary>Subscribes to ConfigurationProcessor.ConfigurationChange on a caller-owned COM object.</summary>
/// <remarks>Dispose the returned subscription to remove the handler from the source.</remarks>
public static class WinGetComConfigurationProcessorConfigurationChangeSubscription
{
    public static IDisposable Subscribe(ConfigurationProcessor source, Windows.Foundation.TypedEventHandler<ConfigurationSet, ConfigurationChangeData> handler)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Subscribe(value => source.ConfigurationChange += value, value => source.ConfigurationChange -= value, handler);
    }

    internal static IDisposable Subscribe(Action<Windows.Foundation.TypedEventHandler<ConfigurationSet, ConfigurationChangeData>> add,
        Action<Windows.Foundation.TypedEventHandler<ConfigurationSet, ConfigurationChangeData>> remove, Windows.Foundation.TypedEventHandler<ConfigurationSet, ConfigurationChangeData> handler) =>
        WinGetComEventSubscription.Subscribe(add, remove, handler);
}
