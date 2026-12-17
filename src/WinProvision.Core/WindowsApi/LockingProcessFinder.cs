// Porte de UniGetUI.PackageEngine.Operations.LockedFiles.LockingProcessFinder — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-78).
using System.ComponentModel;
using System.Diagnostics;
using SystemProcess = System.Diagnostics.Process;

namespace WinProvision.Core.WindowsApi;

/// <summary>Acha e fecha os programas que seguram arquivos da pasta de instalação de um pacote.</summary>
public static class LockingProcessFinder
{
    private const int MaxScannedFiles = 4096;
    private const int FilesPerSession = 64;
    private static readonly TimeSpan ScanBudget = TimeSpan.FromSeconds(2);
    private static readonly string[] ScannedExtensions = [".exe", ".dll", ".pyd", ".node"];
    private static readonly string[] SharedFolderNames = ["site-packages", "dist-packages", "bin"];

    public static async Task<IReadOnlyList<LockingProcess>> FindInFolderAsync(string? folder, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(folder) || !IsScannableFolder(folder))
            return [];

        var detector = new RestartManagerLockDetector();
        var found = new Dictionary<int, LockingProcess>();
        var clock = Stopwatch.StartNew();
        try
        {
            foreach (var chunk in CollectFiles(folder).Chunk(FilesPerSession))
            {
                if (clock.Elapsed >= ScanBudget)
                    break;

                var result = await detector.DetectAsync(chunk, cancellationToken).ConfigureAwait(false);
                foreach (var process in result.Value ?? [])
                {
                    if (process.ProcessId != Environment.ProcessId)
                        found.TryAdd(process.ProcessId, process);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }

        return [.. found.Values.OrderBy(process => process.DisplayName, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Pede às janelas para fechar e encerra os programas de console. Devolve os que continuam abertos.</summary>
    public static IReadOnlyList<LockingProcess> Close(IReadOnlyList<LockingProcess> processes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(processes);
        var survivors = new List<LockingProcess>();
        foreach (var locking in processes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!locking.CanBeClosed || locking.ProcessId == Environment.ProcessId)
            {
                survivors.Add(locking);
                continue;
            }

            try
            {
                using var process = SystemProcess.GetProcessById(locking.ProcessId);
                // PID reaproveitado por outro processo: o que segurava o arquivo já saiu.
                if (process.HasExited || (locking.StartTime != 0 && process.StartTime.ToFileTime() != locking.StartTime))
                    continue;

                if (locking.Kind == LockingProcessKind.Window)
                    process.CloseMainWindow();
                else
                    process.Kill();

                if (!process.WaitForExit(5000))
                    survivors.Add(locking);
            }
            catch (ArgumentException)
            {
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                survivors.Add(locking);
            }
        }

        return survivors;
    }

    /// <summary>Recusa raízes e pastas amplas, onde a busca apontaria programas sem relação com o pacote.</summary>
    public static bool IsScannableFolder(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var root = Path.GetPathRoot(full);
        if (!Directory.Exists(full) || string.IsNullOrEmpty(root) || Same(Path.TrimEndingDirectorySeparator(root), full))
            return false;

        if (SharedFolderNames.Contains(Path.GetFileName(full), StringComparer.OrdinalIgnoreCase))
            return false;

        return !BroadFolders().Any(broad => Same(broad, full)
            || broad.StartsWith(full + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
    }

    private static IEnumerable<string> BroadFolders()
    {
        Environment.SpecialFolder[] special =
        [
            Environment.SpecialFolder.Windows, Environment.SpecialFolder.System, Environment.SpecialFolder.SystemX86,
            Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.CommonProgramFiles, Environment.SpecialFolder.CommonProgramFilesX86,
            Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.UserProfile,
            Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolder.Desktop, Environment.SpecialFolder.MyDocuments,
        ];
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return special.Select(Environment.GetFolderPath)
            .Concat([Path.Join(local, "Programs"), Path.Join(local, "Microsoft", "WinGet", "Packages"),
                Path.TrimEndingDirectorySeparator(Path.GetTempPath())])
            .Where(path => path.Length > 0);
    }

    private static bool Same(string first, string second) => first.Equals(second, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> CollectFiles(string folder)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Offline,
            MaxRecursionDepth = 12,
        };
        return Directory.EnumerateFiles(folder, "*", options)
            .Where(file => ScannedExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
            .Take(MaxScannedFiles);
    }
}
