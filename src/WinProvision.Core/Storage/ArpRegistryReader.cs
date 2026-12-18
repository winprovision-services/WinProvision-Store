// Adaptado de UniGetUI (MIT License) — Copyright (c) 2025 Martí Climent.
// Origem: UniGetUI.PackageEngine.PackageManagerClasses/Manager/Helpers/ArpRegistryHelper.cs
// Mudanças: instância injetável (sem estado estático), ambas as views do registro, cache com TTL de 30 s.
// Ver THIRD-PARTY-NOTICES.md.
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WinProvision.Core.Storage;

/// <summary>
/// Resolves install folders from the Add/Remove Programs (ARP) "Uninstall" keys (HKLM x64/x86 and HKCU x64/x86).
/// The index is built lazily and cached for a short TTL so repeated lookups stay cheap on CPU and disk.
/// </summary>
public sealed partial class ArpRegistryReader : IInstallScopeProbe, IInstallTechnologyProbe
{
    internal const long CacheTtlMs = 30_000;

    private const string UninstallSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    private static readonly (RegistryHive Hive, RegistryView View)[] UninstallRoots =
    [
        (RegistryHive.LocalMachine, RegistryView.Registry64),
        (RegistryHive.LocalMachine, RegistryView.Registry32),
        (RegistryHive.CurrentUser, RegistryView.Registry64),
        (RegistryHive.CurrentUser, RegistryView.Registry32),
    ];

    private readonly Lock _lock = new();
    private readonly Func<long> _clock;
    private Dictionary<string, string>? _index; // normalized DisplayName -> install folder
    private long _indexBuiltAt = long.MinValue;

    public ArpRegistryReader()
        : this(() => Environment.TickCount64)
    {
    }

    internal ArpRegistryReader(Func<long> clockMs)
    {
        _clock = clockMs;
    }

    /// <summary>
    /// Resolves the install folder by matching candidate names against ARP display names.
    /// Exact normalized matches win; otherwise an ARP name that starts with the candidate is accepted (e.g. "7-Zip" vs "7-Zip 23.01").
    /// Returns null when no confident match with a resolvable folder exists.
    /// </summary>
    public string? ResolveByName(params string?[] candidateNames)
    {
        var index = GetIndex();
        if (index.Count == 0)
            return null;

        foreach (var name in candidateNames)
        {
            var target = Normalize(name);
            if (target.Length < 3)
                continue;

            if (index.TryGetValue(target, out var exact))
                return exact;

            // Reverse direction (package name starts with a shorter ARP name) is intentionally excluded:
            // it can match an unrelated app (e.g. "javascript-x" -> "Java").
            if (target.Length < 4)
                continue;

            foreach (var (key, location) in index)
            {
                if (key.StartsWith(target, StringComparison.Ordinal))
                    return location;
            }
        }

        return null;
    }

    public bool IsMachineWide(string packageId, string? displayName)
    {
        if (packageId.StartsWith(@"ARP\", StringComparison.OrdinalIgnoreCase))
            return packageId.StartsWith(@"ARP\Machine\", StringComparison.OrdinalIgnoreCase);

        return IsOnlyIn(displayName, DisplayNames(RegistryHive.LocalMachine), DisplayNames(RegistryHive.CurrentUser));
    }

    /// <summary>
    /// True when the name is registered for all users and not for the current one. <c>winget list</c> may cut long names
    /// with "…", which is then matched as a prefix.
    /// </summary>
    internal static bool IsOnlyIn(string? displayName, IEnumerable<string> machine, IEnumerable<string> user)
    {
        var truncated = displayName?.EndsWith('…') == true;
        var target = Normalize(displayName);
        if (target.Length < 3)
            return false;

        bool Matches(string name) => truncated
            ? Normalize(name).StartsWith(target, StringComparison.Ordinal)
            : Normalize(name) == target;

        return !user.Any(Matches) && machine.Any(Matches);
    }

    public bool IsNonMsiInstall(string? displayName, string? version) =>
        IsOnlyNonMsi(displayName, version, Entries());

    /// <summary>
    /// True quando há entrada com este nome e versão e nenhuma delas é do Windows Installer. Sem entrada, ou com
    /// qualquer uma do Windows Installer, a resposta é não. Nomes cortados com "…" valem como prefixo.
    /// </summary>
    internal static bool IsOnlyNonMsi(string? displayName, string? version,
        IEnumerable<(string Name, string? Version, bool Msi)> entries)
    {
        var truncated = displayName?.EndsWith('…') == true;
        var target = Normalize(displayName);
        if (target.Length < 3 || string.IsNullOrWhiteSpace(version))
            return false;

        var found = false;
        foreach (var entry in entries)
        {
            var name = Normalize(entry.Name);
            if (!(truncated ? name.StartsWith(target, StringComparison.Ordinal) : name == target)
                || !string.Equals(entry.Version, version, StringComparison.OrdinalIgnoreCase))
                continue;
            if (entry.Msi)
                return false;
            found = true;
        }

        return found;
    }

    // Inclui os SystemComponent: pacotes "burn" escondem ali o MSI de mesmo nome.
    private static List<(string Name, string? Version, bool Msi)> Entries()
    {
        var entries = new List<(string, string?, bool)>();
        foreach (var (hive, view) in UninstallRoots)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var root = baseKey.OpenSubKey(UninstallSubKey);
                foreach (var key in root?.GetSubKeyNames() ?? [])
                {
                    using var entry = root!.OpenSubKey(key);
                    if (entry?.GetValue("DisplayName") is string name)
                        entries.Add((name, entry.GetValue("DisplayVersion") as string,
                            entry.GetValue("WindowsInstaller") is int msi && msi == 1));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                // Skip unreadable hives.
            }
        }

        return entries;
    }

    private static List<string> DisplayNames(RegistryHive hive)
    {
        var names = new List<string>();
        foreach (var (_, view) in UninstallRoots.Where(entry => entry.Hive == hive))
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var root = baseKey.OpenSubKey(UninstallSubKey);
                foreach (var name in root?.GetSubKeyNames() ?? [])
                {
                    using var entry = root!.OpenSubKey(name);
                    if (entry?.GetValue("DisplayName") is string displayName)
                        names.Add(displayName);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                // Skip unreadable hives.
            }
        }

        return names;
    }

    /// <summary>
    /// Resolves the install folder for a WinGet LocalPC-style id: <c>ARP\Machine\X64\{key}</c>.
    /// </summary>
    public static string? GetLocationFromEncodedId(string packageId)
    {
        if (string.IsNullOrWhiteSpace(packageId))
            return null;

        var bits = packageId.Split('\\');
        if (bits.Length < 4)
            return null;

        var hive = bits[1] == "Machine" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
        var view = bits[2] == "X86" ? RegistryView.Registry32 : RegistryView.Registry64;

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var entry = baseKey.OpenSubKey(UninstallSubKey + "\\" + bits[3]);
            return entry is null ? null : ReadLocation(entry);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    private Dictionary<string, string> GetIndex()
    {
        lock (_lock)
        {
            var now = _clock();
            if (_index is null || now - _indexBuiltAt > CacheTtlMs)
            {
                _index = BuildIndex();
                _indexBuiltAt = now;
            }

            return _index;
        }
    }

    private static Dictionary<string, string> BuildIndex()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var (hive, view) in UninstallRoots)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var root = baseKey.OpenSubKey(UninstallSubKey);
                if (root is null)
                    continue;

                foreach (var name in root.GetSubKeyNames())
                {
                    try
                    {
                        using var entry = root.OpenSubKey(name);
                        if (entry?.GetValue("DisplayName") is not string displayName)
                            continue;
                        if (entry.GetValue("SystemComponent") is int systemComponent && systemComponent == 1)
                            continue;

                        var normalized = Normalize(displayName);
                        if (normalized.Length < 3 || map.ContainsKey(normalized))
                            continue;

                        var location = ReadLocation(entry);
                        if (location is not null)
                            map[normalized] = location;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                    {
                        // Skip unreadable entries.
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                // Skip unreadable hives.
            }
        }

        return map;
    }

    /// <summary>
    /// Tries InstallLocation, then the folder of DisplayIcon, then the folder of the uninstaller.
    /// </summary>
    private static string? ReadLocation(RegistryKey entry)
    {
        // Registry values may contain unexpanded variables (e.g. %ProgramFiles%).
        if (entry.GetValue("InstallLocation") is string rawLocation && rawLocation.Length > 0)
        {
            var location = Environment
                .ExpandEnvironmentVariables(rawLocation)
                .Trim()
                .Trim('"')
                .TrimEnd('\\');
            if (location.Length > 0 && Directory.Exists(location))
                return location;
        }

        if (entry.GetValue("DisplayIcon") is string displayIcon && displayIcon.Length > 0)
        {
            var iconPath = Environment
                .ExpandEnvironmentVariables(displayIcon)
                .Split(',')[0]
                .Trim()
                .Trim('"');
            var dir = DirectoryOf(iconPath);
            // MSI cached icons live under C:\Windows\Installer; never treat a system folder as an install location.
            if (dir is not null && !IsSystemDirectory(dir))
                return dir;
        }

        if (entry.GetValue("UninstallString") is string uninstall && uninstall.Length > 0)
        {
            var exe = ExtractExecutable(Environment.ExpandEnvironmentVariables(uninstall));
            if (exe is not null && !Path.GetFileName(exe).Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase))
            {
                var dir = DirectoryOf(exe);
                if (dir is not null && !IsSystemDirectory(dir))
                    return dir;
            }
        }

        return null;
    }

    private static string? DirectoryOf(string filePath)
    {
        try
        {
            var dir = Path.GetDirectoryName(filePath);
            return !string.IsNullOrEmpty(dir) && Directory.Exists(dir) ? dir : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    internal static string? ExtractExecutable(string command)
    {
        command = command.Trim();
        if (command.StartsWith('"'))
        {
            var end = command.IndexOf('"', 1);
            return end > 1 ? command[1..end] : null;
        }

        var idx = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return idx >= 0 ? command[..(idx + 4)] : command.Split(' ')[0];
    }

    private static bool IsSystemDirectory(string dir)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return !string.IsNullOrEmpty(windows) && dir.StartsWith(windows, StringComparison.OrdinalIgnoreCase);
    }

    internal static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        value = ParentheticalRegex().Replace(value, " ");
        return NonAlphanumericRegex().Replace(value, string.Empty).ToLowerInvariant();
    }

    [GeneratedRegex(@"\([^)]*\)")]
    private static partial Regex ParentheticalRegex();

    [GeneratedRegex("[^a-zA-Z0-9]")]
    private static partial Regex NonAlphanumericRegex();
}
