using Xunit;

namespace WinProvision.Architecture.Tests;

/// <summary>Administrator rights are requested only through the WinProvision Elevator (Core/Elevation).</summary>
public sealed class ElevationBoundaryTests
{
    [Fact]
    public void NoSourceElevatesOutsideTheWinProvisionElevator()
    {
        var src = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src"));
        string[] forbidden = ["\"runas\"", "requireAdministrator", "highestAvailable", "HighestAvailable", "gsudo.exe", "sudo.exe"];

        // O XML do Task Scheduler exige o valor literal do nível de execução; quem eleva o registro é o IElevationService.
        var allowed = Path.Combine("Platform", "Platform.Scheduler", "ScheduledTaskDefinition.cs");

        var offenders = Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories)
            .Where(path => path.EndsWith(".cs", StringComparison.Ordinal)
                || path.EndsWith(".manifest", StringComparison.Ordinal)
                || path.EndsWith(".csproj", StringComparison.Ordinal))
            .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .Where(path => !path.EndsWith(allowed, StringComparison.Ordinal))
            .Where(path => forbidden.Any(token => File.ReadAllText(path).Contains(token, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.Empty(offenders);
    }
}
