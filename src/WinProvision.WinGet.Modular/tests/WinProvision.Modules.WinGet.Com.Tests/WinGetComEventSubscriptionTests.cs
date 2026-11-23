using Microsoft.Management.Configuration;
using WinProvision.Adapters.WinGet.Com;
using Xunit;

namespace WinProvision.Modules.WinGet.Com.Tests;

public sealed class WinGetComEventSubscriptionTests
{
    [Fact]
    public void ConfigurationChange_subscribes_and_unsubscribes() =>
        Verify<Windows.Foundation.TypedEventHandler<ConfigurationSet, ConfigurationChangeData>>(
            WinGetComConfigurationProcessorConfigurationChangeSubscription.Subscribe, (_, _) => { });

    [Fact]
    public void ProcessorDiagnostics_subscribes_and_unsubscribes() =>
        Verify<System.EventHandler<IDiagnosticInformation>>(
            WinGetComConfigurationProcessorDiagnosticsSubscription.Subscribe, (_, _) => { });

    [Fact]
    public void ConfigurationSetChange_subscribes_and_unsubscribes() =>
        Verify<Windows.Foundation.TypedEventHandler<ConfigurationSet, ConfigurationSetChangeData>>(
            WinGetComConfigurationSetConfigurationSetChangeSubscription.Subscribe, (_, _) => { });

    [Fact]
    public void FactoryDiagnostics_subscribes_and_unsubscribes() =>
        Verify<System.EventHandler<IDiagnosticInformation>>(
            WinGetComIConfigurationSetProcessorFactoryDiagnosticsSubscription.Subscribe, (_, _) => { });

    private static void Verify<T>(Func<Action<T>, Action<T>, T, IDisposable> subscribe, T handler)
        where T : Delegate
    {
        var attached = new List<T>();
        var detached = new List<T>();
        IDisposable subscription = subscribe(attached.Add, detached.Add, handler);
        Assert.Same(handler, Assert.Single(attached));
        Assert.Empty(detached);
        subscription.Dispose();
        subscription.Dispose();
        Assert.Same(handler, Assert.Single(detached));
    }
}
