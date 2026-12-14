namespace WinProvision.Providers.Chocolatey.Interop;

/// <summary>
/// File-system facts the Chocolatey specialists need (install folder, temp work area). Abstracted so health logic is testable.
/// </summary>
public interface IChocolateyFileProbe
{
    /// <summary>Chocolatey install folder (<c>%ChocolateyInstall%</c>, defaulting to <c>%ProgramData%\chocolatey</c>).</summary>
    string InstallDirectory { get; }

    /// <summary>Temp root where the bootstrap stages <c>chocolatey.nupkg</c>.</summary>
    string TempDirectory { get; }

    bool FileExists(string path);

    void CreateDirectory(string path);

    /// <summary>Recursively deletes a directory when present. Throws <see cref="IOException"/> when it is locked.</summary>
    void DeleteDirectoryIfExists(string path);
}

/// <summary>Default implementation backed by the real file system.</summary>
public sealed class SystemChocolateyFileProbe : IChocolateyFileProbe
{
    public string InstallDirectory =>
        Environment.GetEnvironmentVariable("ChocolateyInstall") is { Length: > 0 } configured
            ? configured
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "chocolatey");

    public string TempDirectory => Path.GetTempPath();

    public bool FileExists(string path) => File.Exists(path);

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    public void DeleteDirectoryIfExists(string path)
    {
        if (Directory.Exists(path))
            Directory.Delete(path, recursive: true);
    }
}
