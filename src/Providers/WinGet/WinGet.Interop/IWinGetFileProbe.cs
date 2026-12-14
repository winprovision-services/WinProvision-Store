namespace WinProvision.Providers.WinGet.Interop;

/// <summary>
/// File-system facts the WinGet specialists need (alias location, temp cache). Abstracted so health logic is testable.
/// </summary>
public interface IWinGetFileProbe
{
    /// <summary>Folder that hosts the <c>winget.exe</c> App Execution Alias for the current user.</summary>
    string WindowsAppsDirectory { get; }

    /// <summary>Per-user temp folder (where the WinGet cache lives).</summary>
    string TempDirectory { get; }

    bool FileExists(string path);

    /// <summary>Recursively deletes a directory when present. Throws <see cref="IOException"/> when it is locked.</summary>
    void DeleteDirectoryIfExists(string path);
}

/// <summary>
/// Default implementation backed by the real file system.
/// </summary>
public sealed class SystemWinGetFileProbe : IWinGetFileProbe
{
    public string WindowsAppsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps");

    public string TempDirectory => Path.GetTempPath();

    public bool FileExists(string path) => File.Exists(path);

    public void DeleteDirectoryIfExists(string path)
    {
        if (Directory.Exists(path))
            Directory.Delete(path, recursive: true);
    }
}
