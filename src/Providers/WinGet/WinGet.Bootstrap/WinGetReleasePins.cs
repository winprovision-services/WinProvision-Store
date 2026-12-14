using System.Runtime.InteropServices;

namespace WinProvision.Providers.WinGet.Bootstrap;

/// <summary>A dependency package inside the official dependency archive, with its pinned SHA-256.</summary>
/// <param name="ArchiveEntry">Entry path inside the archive, for example <c>x64/Microsoft.VCLibs.140.00_14.0.33519.0_x64.appx</c>.</param>
/// <param name="Sha256">Lower or upper case hexadecimal SHA-256 of the extracted file.</param>
public sealed record PinnedDependency(string ArchiveEntry, string Sha256);

/// <summary>
/// Official WinGet release files that the direct bootstrap installs. Every file is pinned by SHA-256 and every
/// dependency is listed in install order (dependencies first, <c>AppInstaller</c> last).
/// </summary>
public sealed record WinGetReleasePins(
    string ReleaseTag,
    Uri DependenciesArchive,
    string DependenciesArchiveSha256,
    Uri AppInstallerBundle,
    string AppInstallerBundleSha256,
    IReadOnlyDictionary<string, IReadOnlyList<PinnedDependency>> DependenciesByArchitecture)
{
    /// <summary>
    /// Pins of the official <c>microsoft/winget-cli</c> release <c>v1.30.320</c>. The archive and bundle hashes match the
    /// <c>.txt</c> hash files published in that release, and every extracted file has a valid Microsoft Authenticode signature.
    /// To update, replace all values together after checking the new release's published hashes.
    /// </summary>
    public static WinGetReleasePins Official { get; } = new(
        ReleaseTag: "v1.30.320",
        DependenciesArchive: new Uri("https://github.com/microsoft/winget-cli/releases/download/v1.30.320/DesktopAppInstaller_Dependencies.zip"),
        DependenciesArchiveSha256: "30201a7a84d2204ec2f22729794f86f726cde5c6f33437d1e54a2bc113b500a0",
        AppInstallerBundle: new Uri("https://github.com/microsoft/winget-cli/releases/download/v1.30.320/Microsoft.DesktopAppInstaller_8wekyb3d8bbwe.msixbundle"),
        AppInstallerBundleSha256: "b2e5161a4e767b18965712a709ddb1b9c01e277a315deb0e125637fa2e627a3c",
        DependenciesByArchitecture: new Dictionary<string, IReadOnlyList<PinnedDependency>>(StringComparer.Ordinal)
        {
            ["x64"] =
            [
                new PinnedDependency("x64/Microsoft.VCLibs.140.00_14.0.33519.0_x64.appx", "9c17b521f9d690a1f504da5108ed6eec5669eb3a8fd1331eef43e40d84e74283"),
                new PinnedDependency("x64/Microsoft.VCLibs.140.00.UWPDesktop_14.0.33728.0_x64.appx", "077a3d1a5d0622bd3004dca85f5e192d6e98ec79b83d4aa06766759ea6c09c3d"),
                new PinnedDependency("x64/Microsoft.WindowsAppRuntime.1.8_8000.616.304.0_x64.appx", "a31595cc4b5aebc18466ec24e8d4b566fe0fcafb52d833b6d139b8691d0e5177"),
            ],
            ["arm64"] =
            [
                new PinnedDependency("arm64/Microsoft.VCLibs.140.00_14.0.33519.0_arm64.appx", "c73d0f55dda331f9dcbefc99ff5a420b62120773d2917387639382aa478533ee"),
                new PinnedDependency("arm64/Microsoft.VCLibs.140.00.UWPDesktop_14.0.33728.0_arm64.appx", "831118f2f5cac8e29284e4ecc23bf4236436ccc2ea4a7c225c4946f8cfd29dd3"),
                new PinnedDependency("arm64/Microsoft.WindowsAppRuntime.1.8_8000.616.304.0_arm64.appx", "70a518282c2ce7ff7579870958c059bed48323bef9b1020632ba10c41bac27a0"),
            ],
        });

    /// <summary>Architecture key used by <see cref="DependenciesByArchitecture"/> for the running process.</summary>
    public static string CurrentArchitecture =>
        RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
}
