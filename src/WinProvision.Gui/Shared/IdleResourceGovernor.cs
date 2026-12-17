// Porte adaptado de UniGetUI (IdleMemoryTrimmer e BackgroundEfficiencyMode) — Copyright (c) 2025 Martí Climent —
// MIT License. Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-53).
using System.ComponentModel;

namespace WinProvision.Gui.Shared;

/// <summary>
/// Decide quando o app está ocioso. Depois de todo processamento, e ao sair da tela, libera a memória uma única vez
/// (após <see cref="QuietPeriod"/> sem atividade). Com a janela minimizada e nada em andamento, liga o EcoQoS.
/// Deve ser usado sempre da mesma thread (a de UI).
/// </summary>
public sealed class IdleResourceGovernor(
    Action trimMemory,
    Func<bool, bool> setEfficiencyMode,
    Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    public static readonly TimeSpan QuietPeriod = TimeSpan.FromSeconds(3);

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;
    private readonly List<Func<bool>> _busySources = [];
    private CancellationTokenSource? _pending;
    private bool _onScreen = true;
    private bool _efficiency;
    private bool _wasBusy;

    /// <summary>Devolve falso para nunca ligar o EcoQoS (opção experimental, BLOCO-130). Nulo = permitido. A liberação de memória não muda.</summary>
    public Func<bool>? EfficiencyAllowed { get; set; }

    private bool IsBusy => _busySources.Any(isBusy => isBusy());

    /// <summary>Acompanha um estado de trabalho; reavalia a cada mudança de propriedade do objeto.</summary>
    public void Watch(INotifyPropertyChanged source, Func<bool> isBusy)
    {
        _busySources.Add(isBusy);
        source.PropertyChanged += (_, _) => Refresh();
    }

    /// <summary>Acompanha um estado de trabalho sem notificação própria; quem muda deve chamar <see cref="Refresh"/>.</summary>
    public void Watch(Func<bool> isBusy) => _busySources.Add(isBusy);

    /// <summary>Informa se a janela está visível (não minimizada nem oculta).</summary>
    public void SetOnScreen(bool onScreen)
    {
        if (onScreen == _onScreen)
            return;

        _onScreen = onScreen;
        ApplyEfficiency(IsBusy);
        if (!onScreen)
            ScheduleTrim();
    }

    public void Refresh()
    {
        var busy = IsBusy;
        ApplyEfficiency(busy);
        if (busy == _wasBusy)
            return;

        _wasBusy = busy;
        if (busy)
            CancelTrim();
        else
            ScheduleTrim();
    }

    private void ApplyEfficiency(bool busy)
    {
        var wanted = !_onScreen && !busy && EfficiencyAllowed?.Invoke() != false;
        if (wanted != _efficiency && setEfficiencyMode(wanted))
            _efficiency = wanted;
    }

    private void CancelTrim()
    {
        _pending?.Cancel();
        _pending?.Dispose();
        _pending = null;
    }

    private void ScheduleTrim()
    {
        CancelTrim();
        _pending = new CancellationTokenSource();
        _ = TrimAfterQuietAsync(_pending.Token);
    }

    private async Task TrimAfterQuietAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _delay(QuietPeriod, cancellationToken).ConfigureAwait(false);
            // A coleta bloqueia: fora da thread de UI.
            await Task.Run(trimMemory, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Atividade nova substituiu este pedido.
        }
    }
}
