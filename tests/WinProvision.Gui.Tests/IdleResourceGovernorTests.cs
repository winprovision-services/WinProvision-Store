using Xunit;
using WinProvision.Gui.Shared;

namespace WinProvision.Gui.Tests;

public sealed class IdleResourceGovernorTests
{
    private int _trims;
    private readonly List<bool> _efficiency = [];
    private bool _busy;

    private IdleResourceGovernor Create(Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        var governor = new IdleResourceGovernor(
            () => Interlocked.Increment(ref _trims),
            enabled =>
            {
                _efficiency.Add(enabled);
                return true;
            },
            delay ?? ((_, _) => Task.CompletedTask));
        governor.Watch(() => _busy);
        return governor;
    }

    private async Task<bool> TrimsReachAsync(int expected)
    {
        for (var i = 0; i < 100 && Volatile.Read(ref _trims) < expected; i++)
            await Task.Delay(10);
        return Volatile.Read(ref _trims) == expected;
    }

    [Fact]
    public async Task LiberaMemoriaAoTerminarOProcessamento()
    {
        var governor = Create();

        _busy = true;
        governor.Refresh();
        Assert.Equal(0, _trims);

        _busy = false;
        governor.Refresh();

        Assert.True(await TrimsReachAsync(1));
        Assert.Empty(_efficiency);
    }

    [Fact]
    public void EcoQosSoLigaQuandoMinimizadoEPermitido()
    {
        var allowed = false;
        var governor = Create();
        governor.EfficiencyAllowed = () => allowed;

        governor.SetOnScreen(false);
        Assert.Empty(_efficiency);

        allowed = true;
        governor.Refresh();
        Assert.Equal([true], _efficiency);

        allowed = false;
        governor.Refresh();
        Assert.Equal([true, false], _efficiency);
    }

    [Fact]
    public void OpcaoDeCpuVemLigadaEPassaPeloCatalogo()
    {
        Assert.True(new WinProvision.Contracts.Settings.AppSettings().Interface.OptimizeBackgroundCpu);
        Assert.True(WinProvision.Platform.Settings.SettingCatalog.TryFind("interface.optimizeBackgroundCpu", out var definition));
        var off = WinProvision.Platform.Settings.SettingCatalog.Apply(new WinProvision.Contracts.Settings.AppSettings(), definition, "false").Value!;
        Assert.False(off.Interface.OptimizeBackgroundCpu);
    }

    [Fact]
    public async Task NovaAtividadeCancelaALiberacaoPendente()
    {
        var governor = Create(Task.Delay);

        _busy = true;
        governor.Refresh();
        _busy = false;
        governor.Refresh();
        _busy = true;
        governor.Refresh();
        await Task.Delay(IdleResourceGovernor.QuietPeriod + TimeSpan.FromMilliseconds(500));

        Assert.Equal(0, _trims);
    }

    [Fact]
    public void EcoQosSomenteMinimizadoESemTrabalho()
    {
        var governor = Create();

        governor.SetOnScreen(false);
        _busy = true;
        governor.Refresh();
        _busy = false;
        governor.Refresh();
        governor.SetOnScreen(true);

        Assert.Equal([true, false, true, false], _efficiency);
    }
}
