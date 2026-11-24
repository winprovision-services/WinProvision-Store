using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WinProvision.Core.Services;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class ProtectedElevationTests
{
    private static JsonDocument ReadCases() => JsonDocument.Parse(typeof(ProtectedElevationTests).Assembly
        .GetManifestResourceStream("WinProvision.Core.Tests.ProtectedElevationCases.json")!);

    public static IEnumerable<object[]> UpdateCases()
    {
        using var document = ReadCases();
        foreach (var row in document.RootElement.GetProperty("Update").EnumerateArray())
            yield return [row[0].GetString()!, row[1].GetString()!, row[2].GetString()!,
                row[3].ValueKind == JsonValueKind.Null ? null! : row[3].GetString()!];
    }

    public static IEnumerable<object[]> RequestCases()
    {
        using var document = ReadCases();
        foreach (var row in document.RootElement.GetProperty("Requests").EnumerateArray())
            yield return [row[0].EnumerateArray().Select(item => item.GetString()!).ToArray(), row[1].GetBoolean()];
    }

    public static IEnumerable<object[]> WindowsAppsCases()
    {
        using var document = ReadCases();
        foreach (var row in document.RootElement.GetProperty("WindowsApps").EnumerateArray())
            yield return [row[0].GetBoolean(), row[1].GetString()!, row[2].GetBoolean()];
    }

    [Theory]
    [MemberData(nameof(UpdateCases))]
    public void StagesOnlyVerifiedBytesAndCleansUp(string scenario, string original, string downloaded, string? expectedError)
    {
        var work = Directory.CreateTempSubdirectory();
        string stage = Path.Combine(work.FullName, "operation");
        string source = Path.Combine(work.FullName, "download.exe");
        try
        {
            File.WriteAllText(source, downloaded);
            string? digest = scenario == "missing-digest"
                ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(original)));
            var operation = ProtectedPreparation.ReadAppUpdate();
            string junction = Path.Combine(work.FullName, "redirect");
            if (scenario == "redirected-stage-parent")
            {
                CreateJunction(junction, work.FullName);
                stage = Path.Combine(junction, "operation");
            }

            void Prepare()
            {
                using var preparation = ProtectedPreparation.Create(stage, path => Directory.CreateDirectory(path));
                if (scenario == "redirected-source")
                {
                    CreateJunction(junction, work.FullName);
                    source = Path.Combine(junction, "download.exe");
                }

                string copy = preparation.Stage(operation, source, digest, path => new FileStream(path, FileMode.CreateNew));
                Assert.Equal(original, File.ReadAllText(copy));
                if (scenario == "downstream-error") throw new InvalidDataException("Falha depois da preparação.");
            }

            if (expectedError is null)
                Prepare();
            else
                Assert.Contains(expectedError, Assert.Throws<InvalidDataException>(Prepare).Message);
            Assert.False(Directory.Exists(Path.Combine(work.FullName, "operation")));
        }
        finally
        {
            string junction = Path.Combine(work.FullName, "redirect");
            if (Directory.Exists(junction)) Directory.Delete(junction);
            work.Delete(recursive: true);
        }
    }

    [Theory]
    [MemberData(nameof(RequestCases))]
    public void UpdateDispatchValidatesOnlyTheDownloadNameAndPid(string[] request, bool expected)
        => Assert.Equal(expected, DeferredAppUpdate.IsValidStageRequest(request));

    private static void CreateJunction(string junction, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(junction, target);
            return;
        }
        var start = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (string argument in new[] { "/d", "/c", "mklink", "/J", junction, target })
            start.ArgumentList.Add(argument);
        using var process = System.Diagnostics.Process.Start(start)!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    [Theory]
    [MemberData(nameof(WindowsAppsCases))]
    public void AllowsOnlyTheKnownOpaqueWindowsAppsRoot(bool readableRoot, string owner, bool expected)
    {
        if (!OperatingSystem.IsWindows()) return;
        var managed = ApplicationElevationProfile.ManagedExecutable;
        string root = ApplicationElevationProfile.ResolveRoot(managed.Root)!;
        string executable = Path.Combine(root, managed.PackagePrefix + "1.0_x64" + managed.PublisherSuffix, managed.FileName);

        FileSystemSecurity ReadAcl(FileSystemInfo path)
        {
            if (!readableRoot && path.FullName == root) throw new UnauthorizedAccessException();
            FileSystemSecurity security = path is FileInfo ? new FileSecurity() : new DirectorySecurity();
            security.SetSecurityDescriptorSddlForm($"O:{(path is FileInfo ? owner : "SY")}D:(A;;FA;;;SY)(A;;FR;;;BU)");
            return security;
        }

        Assert.Equal(expected, ReleaseElevationPaths.IsProtected(executable, systemManaged: managed, readAcl: ReadAcl));
        if (!readableRoot)
            Assert.False(ReleaseElevationPaths.IsProtected(executable, readAcl: ReadAcl));
    }
}
