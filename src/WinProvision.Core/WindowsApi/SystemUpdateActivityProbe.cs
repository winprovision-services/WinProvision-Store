using WinProvision.Contracts.Updates;

namespace WinProvision.Core.WindowsApi;

/// <summary>
/// Decide se é seguro trocar o binário do WinProvision: nenhuma outra instância <c>winprovision</c> em execução e o
/// instalador do Windows livre. Qualquer falha de consulta resulta em <see cref="UpdateActivityState.Unknown"/>.
/// </summary>
public sealed class SystemUpdateActivityProbe : IUpdateActivityProbe
{
    private const string ProcessName = "winprovision";

    public UpdateActivityState Query()
    {
        try
        {
            if (CountOtherInstances() > 0)
                return UpdateActivityState.OtherWinProvisionRunning;

            return WindowsInstallerLock.ProbeMutex() switch
            {
                true => UpdateActivityState.InstallerBusy,
                false => UpdateActivityState.Idle,
                null => UpdateActivityState.Unknown,
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return UpdateActivityState.Unknown;
        }
    }

    private static int CountOtherInstances()
    {
        var self = Environment.ProcessId;
        var others = 0;
        foreach (var process in System.Diagnostics.Process.GetProcessesByName(ProcessName))
        {
            using (process)
            {
                if (process.Id != self)
                    others++;
            }
        }

        return others;
    }
}
