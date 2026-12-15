using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.System.Threading;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;

namespace WinProvision.Core.WindowsApi;

/// <summary>
/// Aplica prioridade <c>BelowNormal</c> e EcoQoS ao processo atual via CsWin32. Chamado apenas quando o
/// <c>winprovision</c> roda como tarefa em segundo plano; não altera processos de terceiros.
/// </summary>
public sealed class ProcessEfficiencyController : IProcessEfficiencyController
{
    public unsafe OperationResult ApplyBackgroundMode()
    {
        var process = PInvoke.GetCurrentProcess();

        if (!PInvoke.SetPriorityClass(process, PROCESS_CREATION_FLAGS.BELOW_NORMAL_PRIORITY_CLASS))
        {
            return OperationResult.Fail(OperationErrorCode.Unknown,
                $"SetPriorityClass falhou: {Marshal.GetLastWin32Error()}.");
        }

        var throttling = new PROCESS_POWER_THROTTLING_STATE
        {
            Version = PInvoke.PROCESS_POWER_THROTTLING_CURRENT_VERSION,
            ControlMask = PInvoke.PROCESS_POWER_THROTTLING_EXECUTION_SPEED,
            StateMask = PInvoke.PROCESS_POWER_THROTTLING_EXECUTION_SPEED,
        };

        var applied = PInvoke.SetProcessInformation(
            process,
            PROCESS_INFORMATION_CLASS.ProcessPowerThrottling,
            &throttling,
            (uint)sizeof(PROCESS_POWER_THROTTLING_STATE));

        return applied
            ? OperationResult.Ok("prioridade BelowNormal e EcoQoS aplicados.")
            : OperationResult.Fail(OperationErrorCode.Unknown,
                $"SetProcessInformation (EcoQoS) falhou: {Marshal.GetLastWin32Error()}.");
    }
}
