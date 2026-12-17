using WinProvision.Core.Network;
using Xunit;

namespace WinProvision.Core.Tests;

/// <summary>BLOCO-134: espera pela Internet antes de tarefas de rede.</summary>
public sealed class InternetConnectivityTests
{
    [Fact]
    public async Task ReturnsAtOnceWhenTheSystemReportsInternet()
    {
        var httpCalls = 0;
        var connectivity = new InternetConnectivity(() => true, (_, _) => { httpCalls++; return Task.FromResult(true); });

        Assert.True(await connectivity.WaitAsync());
        Assert.Equal(0, httpCalls);
    }

    [Fact]
    public async Task KeepsPollingUntilTheConnectionComesBack()
    {
        var polls = 0;
        var connectivity = new InternetConnectivity(() => ++polls >= 3, (_, _) => Task.FromResult(false), (_, _) => Task.CompletedTask);

        Assert.True(await connectivity.WaitAsync());
        Assert.Equal(3, polls);
    }

    [Fact]
    public async Task HttpCheckAloneCountsAsConnected()
    {
        var connectivity = new InternetConnectivity(() => false, (_, _) => Task.FromResult(true), (_, _) => Task.CompletedTask);
        Assert.True(await connectivity.WaitAsync());
    }

    [Fact]
    public async Task GivesUpAfterTheTimeoutInsteadOfBlocking()
    {
        var connectivity = new InternetConnectivity(() => false, (_, _) => Task.FromResult(false));

        Assert.False(await connectivity.WaitAsync(TimeSpan.FromMilliseconds(150)));
    }

    [Fact]
    public async Task ConcurrentCallersShareOneWait()
    {
        var polls = 0;
        var release = new TaskCompletionSource();
        var connectivity = new InternetConnectivity(
            () => Volatile.Read(ref polls) > 0,
            (_, _) => Task.FromResult(false),
            async (_, _) =>
            {
                await release.Task;
                Interlocked.Increment(ref polls);
            });

        var first = connectivity.WaitAsync();
        var second = connectivity.WaitAsync();
        release.SetResult();

        Assert.True(await first);
        Assert.True(await second);
        Assert.Equal(1, polls);
    }

    [Fact]
    public async Task CallerCanStopWaitingWithoutBreakingTheOthers()
    {
        var release = new TaskCompletionSource();
        var up = false;
        var connectivity = new InternetConnectivity(() => up, (_, _) => Task.FromResult(false), (_, _) => release.Task);
        using var cancel = new CancellationTokenSource();

        var impatient = connectivity.WaitAsync(cancellationToken: cancel.Token);
        var patient = connectivity.WaitAsync();
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => impatient);

        up = true;
        release.SetResult();
        Assert.True(await patient);
    }
}
