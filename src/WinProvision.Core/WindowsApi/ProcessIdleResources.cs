// Porte adaptado de UniGetUI (IdleMemoryTrimmer, MemoryTrimmer e BackgroundEfficiencyMode) —
// Copyright (c) 2025 Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI.
// Ver THIRD-PARTY-NOTICES.md (BLOCO-53).
using System.Runtime;
using Windows.Win32;
using Windows.Win32.System.Threading;

namespace WinProvision.Core.WindowsApi;

/// <summary>
/// Devolve recursos do processo atual ao Windows quando não há trabalho: memória (GC compactado + working set)
/// e CPU (EcoQoS). Não altera a classe de prioridade, que seria herdada pelos processos filhos.
/// </summary>
public static class ProcessIdleResources
{
    /// <summary>Coleta e compacta todo o heap e esvazia o working set. Bloqueia: chamar fora da thread de UI.</summary>
    public static void TrimMemory()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);

        PInvoke.SetProcessWorkingSetSize(PInvoke.GetCurrentProcess(), unchecked((nuint)(-1)), unchecked((nuint)(-1)));
    }

    /// <summary>Liga o EcoQoS ou devolve o controle ao Windows (padrão). Retorna false se a API recusar.</summary>
    public static unsafe bool SetEfficiencyMode(bool enabled)
    {
        var mask = enabled ? PInvoke.PROCESS_POWER_THROTTLING_EXECUTION_SPEED : 0;
        var state = new PROCESS_POWER_THROTTLING_STATE
        {
            Version = PInvoke.PROCESS_POWER_THROTTLING_CURRENT_VERSION,
            ControlMask = mask,
            StateMask = mask,
        };

        return PInvoke.SetProcessInformation(
            PInvoke.GetCurrentProcess(),
            PROCESS_INFORMATION_CLASS.ProcessPowerThrottling,
            &state,
            (uint)sizeof(PROCESS_POWER_THROTTLING_STATE));
    }
}
