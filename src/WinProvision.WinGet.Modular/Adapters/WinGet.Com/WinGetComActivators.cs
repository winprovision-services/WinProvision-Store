using System.Runtime.InteropServices;
using WinRT;

namespace WinProvision.Adapters.WinGet.Com;

public readonly record struct WinGetComClass(Guid Clsid, Guid Iid, Guid InProcessClsid);

public interface IWinGetComActivator
{
    T Activate<T>(WinGetComClass comClass) where T : class;
}

public sealed partial class WinGetOutOfProcessComActivator : IWinGetComActivator
{
    private const uint ClsctxAll = 0x17;

    public T Activate<T>(WinGetComClass comClass) where T : class
    {
        Guid clsid = comClass.Clsid;
        Guid iid = comClass.Iid;
        nint unknown = 0;
        try
        {
            Marshal.ThrowExceptionForHR(CoCreateInstance(ref clsid, 0,
                ClsctxAll, ref iid, out unknown));
            return MarshalGeneric<T>.FromAbi(unknown);
        }
        finally { if (unknown != 0) Marshal.Release(unknown); }
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(ref Guid clsid, nint outer, uint context, ref Guid iid, out nint instance);
}

public sealed partial class WinGetInProcessComActivator : IWinGetComActivator
{
    private const uint LoadLibrarySearchDllLoadDir = 0x00000100;
    private const uint LoadLibrarySearchDefaultDirs = 0x00001000;
    private static readonly Lazy<(nint Engine, nint Shim)> Modules = new(LoadModules);

    public unsafe T Activate<T>(WinGetComClass comClass) where T : class
    {
        nint module = Modules.Value.Shim;
        nint factory = 0;
        nint instance = 0;
        try
        {
            Guid classId = comClass.InProcessClsid;
            Guid factoryId = new("00000001-0000-0000-C000-000000000046");
            var getFactory = (delegate* unmanaged[Stdcall]<Guid*, Guid*, nint*, int>)NativeLibrary.GetExport(module, "DllGetClassObject");
            Marshal.ThrowExceptionForHR(getFactory(&classId, &factoryId, &factory));
            var create = (delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)(*(nint**)factory)[3];
            Guid interfaceId = comClass.Iid;
            Marshal.ThrowExceptionForHR(create(factory, 0, &interfaceId, &instance));
            return MarshalGeneric<T>.FromAbi(instance);
        }
        finally
        {
            if (instance != 0) Marshal.Release(instance);
            if (factory != 0) Marshal.Release(factory);
        }
    }

    private static (nint Engine, nint Shim) LoadModules()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "Tool", "winget-com");
        string enginePath = Path.Combine(root, "WindowsPackageManager.dll");
        string shimPath = Path.Combine(root, "Microsoft.Management.Deployment.InProc.dll");
        uint flags = LoadLibrarySearchDllLoadDir | LoadLibrarySearchDefaultDirs;
        nint engine = LoadModule(enginePath, flags);
        try
        {
            nint shim = WinProvision.WinGet.Host.InProcBootstrap.Run(() => LoadModule(shimPath, flags));
            return (engine, shim);
        }
        catch
        {
            NativeLibrary.Free(engine);
            throw;
        }
    }

    private static nint LoadModule(string path, uint flags)
    {
        nint module = LoadLibraryEx(path, 0, flags);
        if (module == 0)
        {
            int hresult = Marshal.GetHRForLastWin32Error();
            throw new COMException($"WinGet COM initialization failed while loading {Path.GetFileName(path)}.", hresult);
        }
        return module;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "LoadLibraryExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint LoadLibraryEx(string fileName, nint file, uint flags);
}
