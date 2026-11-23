using System.Runtime.InteropServices;
using System.Security.Principal;
using WinRT;

namespace WinProvision.Adapters.WinGet.Com;

public sealed partial class WinGetManualComActivator : IWinGetComActivator
{
    public T Activate<T>(WinGetComClass comClass) where T : class
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            throw new COMException("A ativação manual exige um processo elevado.", unchecked((int)0x80070005));

        nint instance = 0;
        try
        {
            Marshal.ThrowExceptionForHR(CreateInstance(comClass.Clsid, comClass.Iid, 0, out instance));
            return MarshalGeneric<T>.FromAbi(instance);
        }
        finally
        {
            if (instance != 0) Marshal.Release(instance);
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32)]
    [LibraryImport("winrtact.dll", EntryPoint = "WinGetServerManualActivation_CreateInstance")]
    private static partial int CreateInstance(in Guid clsid, in Guid iid, uint flags, out nint instance);
}
