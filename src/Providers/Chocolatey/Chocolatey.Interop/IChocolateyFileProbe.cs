using WinProvision.Core.Security;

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

    /// <summary>True quando o executável tem assinatura válida do publicador do Chocolatey.</summary>
    bool IsTrustedExecutable(string path);

    void CreateDirectory(string path);

    /// <summary>Recursively deletes a directory when present. Throws <see cref="IOException"/> when it is locked.</summary>
    void DeleteDirectoryIfExists(string path);
}

/// <summary>Default implementation backed by the real file system.</summary>
public sealed class SystemChocolateyFileProbe : IChocolateyFileProbe
{
    // Só a variável de máquina: uma variável de usuário não pode redirecionar um binário que vai rodar elevado.
    public string InstallDirectory =>
        Environment.GetEnvironmentVariable("ChocolateyInstall", EnvironmentVariableTarget.Machine) is { Length: > 0 } configured
            ? configured
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "chocolatey");

    public string TempDirectory => Path.GetTempPath();

    public bool FileExists(string path) => File.Exists(path);

    public bool IsTrustedExecutable(string path) => AuthenticodeVerifier.IsSignedBy(path, ChocolateyIdentity.Publisher);

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    public void DeleteDirectoryIfExists(string path)
    {
        if (Directory.Exists(path))
            Directory.Delete(path, recursive: true);
    }
}
