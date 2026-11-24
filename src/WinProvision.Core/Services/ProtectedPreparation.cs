using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using WinProvision.Elevation;

namespace WinProvision.Core.Services;

internal sealed class ProtectedPreparation : IDisposable
{
    private const string ResourceName = "WinProvision.Core.ProtectedPreparation.v1.json";
    private const string InstallDirectoryArgument = "/DIR={InstallDirectory}";
    private readonly DirectoryInfo _directory;
    private bool _handedOff;

    private ProtectedPreparation(DirectoryInfo directory) => _directory = directory;

    [SupportedOSPlatform("windows")]
    internal static ProtectedPreparation Create(string root, bool allowObserver = false) =>
        Create(root, path => CreateDirectory(path, allowObserver));

    internal static ProtectedPreparation Create(string root, Action<string> createDirectory)
    {
        RejectReparsePoints(Path.GetDirectoryName(root)!);
        createDirectory(root);
        return new ProtectedPreparation(new DirectoryInfo(root));
    }

    internal static ProtectedOperation ReadAppUpdate()
    {
        using var stream = typeof(ProtectedPreparation).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidDataException("Catálogo de preparo protegido ausente.");
        using var document = JsonDocument.Parse(stream);
        var operation = document.RootElement.GetProperty("AppUpdate");
        return new ProtectedOperation(operation.GetProperty("target").GetString()!,
            operation.GetProperty("arguments").EnumerateArray().Select(item => item.GetString()!).ToArray(),
            operation.GetProperty("hashSource").GetString()!, operation.GetProperty("publisher").GetString()!,
            operation.GetProperty("maximumBytes").GetInt64());
    }

    internal string Stage(ProtectedOperation operation, string download, string? officialReleaseDigest,
        Func<string, FileStream> createFile)
    {
        if (operation.HashSource != "OfficialRelease" || operation.Publisher != "VerifiedReleaseDigest"
            || officialReleaseDigest is not { Length: 64 } || !officialReleaseDigest.All(Uri.IsHexDigit))
            throw new InvalidDataException("SHA-256 oficial do preparo protegido ausente ou inválido.");

        RejectReparsePoints(_directory.FullName);
        RejectReparsePoints(download);
        string target = Path.Combine(_directory.FullName, operation.Target);
        if (OperatingSystem.IsWindows())
            CopyPinnedDownload(download, target, operation.MaximumBytes, createFile);
        else
        {
            using var input = File.OpenRead(download);
            CopyDownload(input, target, operation.MaximumBytes, createFile);
        }
        RejectReparsePoints(target);
        ElevationIntegrityVerifier.VerifySha256(target, officialReleaseDigest);
        return target;
    }

    [SupportedOSPlatform("windows")]
    private static void CopyPinnedDownload(string download, string target, long maximumBytes, Func<string, FileStream> createFile)
    {
        var directories = new Stack<string>();
        for (string? directory = Path.GetDirectoryName(download); directory is not null; directory = Path.GetDirectoryName(directory))
            directories.Push(directory);

        var handles = new Stack<SafeFileHandle>();
        try
        {
            foreach (string directory in directories)
                handles.Push(TemporaryDirectoryTraversal.OpenPinnedDirectory(directory));
            using var source = TemporaryDirectoryTraversal.OpenPinnedFile(download);
            using var input = new FileStream(source, FileAccess.Read);
            CopyDownload(input, target, maximumBytes, createFile);
        }
        finally
        {
            while (handles.TryPop(out var handle)) handle.Dispose();
        }
    }

    private static void CopyDownload(FileStream input, string target, long maximumBytes, Func<string, FileStream> createFile)
    {
        if (input.Length <= 0 || input.Length > maximumBytes)
            throw new InvalidDataException("Tamanho inválido para o instalador de atualização.");
        using var output = createFile(target);
        input.CopyTo(output);
    }

    internal void HandOff() => _handedOff = true;

    public void Dispose()
    {
        if (_handedOff) return;
        RejectReparsePoints(_directory.FullName);
        _directory.Delete(recursive: true);
    }

    internal static void RejectReparsePoints(string path)
    {
        for (string? current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
        {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("O preparo protegido não aceita links ou pontos de reanálise.");
        }
    }

    [SupportedOSPlatform("windows")]
    internal static FileStream CreateFile(string path, bool allowObserver = false)
    {
        var security = new FileSecurity();
        security.SetSecurityDescriptorSddlForm("O:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)" + (allowObserver ? "(A;;GRGX;;;BU)" : ""));
        return new FileInfo(path).Create(FileMode.CreateNew, FileSystemRights.Write, FileShare.None,
            81920, FileOptions.SequentialScan, security);
    }

    [SupportedOSPlatform("windows")]
    internal static void CreateDirectory(string path, bool allowObserver = false)
    {
        RejectReparsePoints(Path.GetDirectoryName(path)!);
        var security = new DirectorySecurity();
        security.SetSecurityDescriptorSddlForm("O:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)" +
            (allowObserver ? "(A;;GRGX;;;BU)" : ""));
        var descriptor = GCHandle.Alloc(security.GetSecurityDescriptorBinaryForm(), GCHandleType.Pinned);
        try
        {
            var attributes = new SecurityAttributes
            {
                Length = Marshal.SizeOf<SecurityAttributes>(),
                Descriptor = descriptor.AddrOfPinnedObject()
            };
            if (!CreateDirectoryNative(path, ref attributes))
                throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
        finally { descriptor.Free(); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        internal int Length;
        internal IntPtr Descriptor;
        internal int InheritHandle;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateDirectoryW", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateDirectoryNative(string path, ref SecurityAttributes attributes);

    internal sealed record ProtectedOperation(string Target, string[] Arguments, string HashSource,
        string Publisher, long MaximumBytes)
    {
        internal IReadOnlyList<string> BuildArguments(string installDirectory) =>
            Arguments.Select(argument => argument == InstallDirectoryArgument ? "/DIR=" + installDirectory : argument).ToArray();
    }
}
