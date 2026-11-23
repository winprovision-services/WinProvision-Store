using System.Runtime.InteropServices;
using System.Xml.Linq;
using WinProvision.WinGet.Host;
using Xunit;
using Xunit.Abstractions;

namespace WinProvision.Modules.WinGet.Com.Tests;

public sealed class WinGetHostManifestTests(ITestOutputHelper output)
{
    private const string Windows10And11 = "{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}";

    [Fact]
    public void Process_hosting_com_tests_supports_current_windows()
    {
        string path = Environment.ProcessPath!;
        bool compatible = WindowsCompatibility.Verify(out int error);
        output.WriteLine($"{path} PID={Environment.ProcessId} VerifyVersionInfoW={compatible} win32={error}");
        Assert.True(compatible, $"VerifyVersionInfoW returned Win32 {error} in {path}");
        AssertSupportedOs(path);
    }

    [HostInventoryFact]
    [Trait("Category", "COM-Environment")]
    public void Windows_compatibility_is_declared_by_each_executable_in_the_inventory()
    {
        string inventory = Environment.GetEnvironmentVariable("WINPROVISION_HOST_MANIFEST_CASES")!;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string line in File.ReadLines(inventory))
        {
            string[] row = line.Split('\t');
            Assert.Equal(2, row.Length);
            Assert.True(seen.Add(row[0]), row[0]);
            AssertSupportedOs(row[1]);
            output.WriteLine($"{row[0]} {row[1]}");
        }
        foreach (string required in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "com-host-inventory.txt")))
            Assert.Contains(required, seen);
    }

    private static void AssertSupportedOs(string path)
    {
        Assert.True(File.Exists(path), path);
        nint module = LoadLibraryEx(path, 0, 0x22);
        Assert.True(module != 0, $"Reading PE resources failed for {path}: {Marshal.GetLastPInvokeError()}");
        try
        {
            nint resource = FindResource(module, 1, 24);
            Assert.True(resource != 0, $"Missing executable manifest in {path}");
            int size = checked((int)SizeofResource(module, resource));
            nint bytes = LockResource(LoadResource(module, resource));
            Assert.True(size > 0 && bytes != 0, $"Unreadable executable manifest in {path}");
            var manifest = new byte[size];
            Marshal.Copy(bytes, manifest, 0, size);
            using var stream = new MemoryStream(manifest);
            XNamespace compatibility = "urn:schemas-microsoft-com:compatibility.v1";
            Assert.Contains(XDocument.Load(stream).Descendants(compatibility + "supportedOS"),
                element => string.Equals((string?)element.Attribute("Id"), Windows10And11, StringComparison.OrdinalIgnoreCase));
        }
        finally { FreeLibrary(module); }
    }

    [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", ExactSpelling = true, SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern nint LoadLibraryEx(string path, nint file, uint flags);
    [DllImport("kernel32.dll", EntryPoint = "FindResourceW", ExactSpelling = true)]
    private static extern nint FindResource(nint module, nint name, nint type);
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern uint SizeofResource(nint module, nint resource);
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern nint LoadResource(nint module, nint resource);
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern nint LockResource(nint resource);
    [DllImport("kernel32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FreeLibrary(nint module);
}

public sealed class HostInventoryFactAttribute : FactAttribute
{
    public HostInventoryFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WINPROVISION_HOST_MANIFEST_CASES")))
            Skip = "Set WINPROVISION_HOST_MANIFEST_CASES to the TSV inventory of built hosts.";
    }
}
