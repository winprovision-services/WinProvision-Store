using Microsoft.Management.Configuration;
using Windows.Foundation;

namespace WinProvision.Adapters.WinGet.Com;

/// <summary>Subscribes to ConfigurationSet.ConfigurationSetChange on a caller-owned COM object.</summary>
/// <remarks>Dispose the returned subscription to remove the handler from the source.</remarks>
public static class WinGetComConfigurationSetConfigurationSetChangeSubscription
{
    public static IDisposable Subscribe(ConfigurationSet source, Windows.Foundation.TypedEventHandler<ConfigurationSet, ConfigurationSetChangeData> handler)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Subscribe(value => source.ConfigurationSetChange += value, value => source.ConfigurationSetChange -= value, handler);
    }

    internal static IDisposable Subscribe(Action<Windows.Foundation.TypedEventHandler<ConfigurationSet, ConfigurationSetChangeData>> add,
        Action<Windows.Foundation.TypedEventHandler<ConfigurationSet, ConfigurationSetChangeData>> remove, Windows.Foundation.TypedEventHandler<ConfigurationSet, ConfigurationSetChangeData> handler) =>
        WinGetComEventSubscription.Subscribe(add, remove, handler);
}
