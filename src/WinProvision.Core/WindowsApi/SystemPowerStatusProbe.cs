using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.System.Power;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;

namespace WinProvision.Core.WindowsApi;

/// <summary>
/// Lê <c>GetSystemPowerStatus</c> (CsWin32). <c>ACLineStatus</c> 1 = tomada, 0 = bateria, 255 = desconhecido.
/// Falhas e valores desconhecidos viram <see cref="PowerSource.Unknown"/>, que não adia tarefas.
/// </summary>
public sealed class SystemPowerStatusProbe : IPowerStatusProbe
{
    public OperationResult<PowerSource> Query()
    {
        if (!PInvoke.GetSystemPowerStatus(out var status))
        {
            return OperationResults.Fail<PowerSource>(OperationErrorCode.Unknown,
                $"GetSystemPowerStatus falhou: {Marshal.GetLastWin32Error()}.");
        }

        return OperationResults.Ok(Map(status.ACLineStatus));
    }

    internal static PowerSource Map(byte acLineStatus) => acLineStatus switch
    {
        1 => PowerSource.Ac,
        0 => PowerSource.Battery,
        _ => PowerSource.Unknown,
    };
}
