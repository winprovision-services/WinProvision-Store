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

    /// <summary>Indica se a economia de bateria do Windows está ligada.</summary>
    public bool IsBatterySaverOn() => PInvoke.GetSystemPowerStatus(out var status) && status.SystemStatusFlag == 1;

    /// <summary>Indica se a conexão atual é limitada (franquia ou cobrança por uso).</summary>
    public static bool IsNetworkMetered() =>
        Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile()?.GetConnectionCost().NetworkCostType
            is Windows.Networking.Connectivity.NetworkCostType.Fixed
            or Windows.Networking.Connectivity.NetworkCostType.Variable;

    internal static PowerSource Map(byte acLineStatus) => acLineStatus switch
    {
        1 => PowerSource.Ac,
        0 => PowerSource.Battery,
        _ => PowerSource.Unknown,
    };
}
