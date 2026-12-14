using System.Runtime.InteropServices;

namespace WinProvision.Providers.WinGet.Interop.WinRt;

/// <summary>
/// Source-generated interop to the WinRT string helpers in <c>combase.dll</c>. <c>LibraryImport</c> keeps this AOT-safe
/// (no runtime marshalling stubs, no reflection).
/// </summary>
internal static unsafe partial class WinRtNative
{
    [LibraryImport("combase.dll")]
    internal static partial int WindowsDeleteString(nint hstring);

    [LibraryImport("combase.dll")]
    internal static partial char* WindowsGetStringRawBuffer(nint hstring, uint* length);
}
