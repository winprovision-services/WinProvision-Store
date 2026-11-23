using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WinProvision.WinGet.Host;

internal static class WindowsCompatibility
{
    internal static bool Verify(out int win32Error)
    {
        var version = new VersionInfo
        {
            Size = (uint)Marshal.SizeOf<VersionInfo>(),
            Major = 10,
            Build = 18362,
            CsdVersion = string.Empty
        };
        const uint fields = 1 | 2 | 4 | 16 | 32;
        ulong conditions = 0;
        foreach (uint field in new uint[] { 1, 2, 4, 16, 32 })
            conditions = VerSetConditionMask(conditions, field, 3);

        bool result = VerifyVersionInfo(ref version, fields, conditions);
        win32Error = result ? 0 : Marshal.GetLastPInvokeError();
        return result;
    }

    internal static bool? ReadTokenElevation(SafeAccessTokenHandle token) =>
        GetTokenInformation(token, 20, out int elevation, sizeof(int), out _) ? elevation != 0 : null;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct VersionInfo
    {
        public uint Size, Major, Minor, Build, Platform;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string CsdVersion;
        public ushort ServicePackMajor, ServicePackMinor, SuiteMask;
        public byte ProductType, Reserved;
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern ulong VerSetConditionMask(ulong mask, uint type, byte condition);

    [DllImport("kernel32.dll", EntryPoint = "VerifyVersionInfoW", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool VerifyVersionInfo(ref VersionInfo version, uint fields, ulong conditions);

    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetTokenInformation(SafeAccessTokenHandle token, int infoClass,
        out int elevation, int length, out int returnedLength);
}
