// Porte parcial de UniGetUI.PackageEngine.Managers.MicrosoftStore/Internal/InstalledAppxIndex.cs.
// Copyright (c) 2025 Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI/blob/main/LICENSE
// Adaptado: leitura do repositório AppModel do registro e índice com TTL. Nomes localizados ("ms-resource:" e "@{...}")
// são resolvidos com SHLoadIndirectString (BuildIndirectStringCandidates, ResolveDisplayName, AppxNative).
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using Microsoft.Win32;

namespace WinProvision.Providers.MicrosoftStore.Inventory;

/// <summary>
/// One MSIX/AppX package registered for the current user: its full name (<c>Name_Version_Arch_ResourceId_PublisherId</c>),
/// the raw <c>DisplayName</c> value and its install folder.
/// </summary>
public sealed record InstalledAppxPackage(string FullName, string RawDisplayName, string InstallLocation)
{
    private string[] Parts => FullName.Split('_');

    public string Name => Parts[0];

    public string Version => Parts.Length >= 5 ? Parts[1] : string.Empty;

    public string ResourceId => Parts.Length >= 5 ? Parts[3] : string.Empty;

    public string PublisherId => Parts.Length >= 5 ? Parts[^1] : string.Empty;

    /// <summary>The package family name, <c>Name_PublisherId</c>.</summary>
    public string FamilyName => PublisherId.Length > 0 ? $"{Name}_{PublisherId}" : string.Empty;

    /// <summary>Resource packs (<c>_split.scale-200_</c>) carry no app of their own.</summary>
    public bool IsResourcePack => ResourceId.StartsWith("split.", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Enumerates the AppX packages registered for the current user. Replaceable for tests.</summary>
public interface IAppxPackageSource
{
    IReadOnlyList<InstalledAppxPackage> ReadPackages();
}

/// <summary>Reads the AppModel repository key of the current user, which lists every registered package.</summary>
public sealed class RegistryAppxPackageSource : IAppxPackageSource
{
    private const string AppxRepositoryKey =
        @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

    public IReadOnlyList<InstalledAppxPackage> ReadPackages()
    {
        if (!OperatingSystem.IsWindows())
            return [];

        List<InstalledAppxPackage> packages = [];
        using RegistryKey? root = Registry.CurrentUser.OpenSubKey(AppxRepositoryKey);
        if (root is null)
            return packages;

        foreach (string fullName in root.GetSubKeyNames())
        {
            try
            {
                using RegistryKey? entry = root.OpenSubKey(fullName);
                if (entry?.GetValue("PackageRootFolder") is not string location
                    || location.Length == 0
                    || !Directory.Exists(location))
                {
                    continue;
                }

                packages.Add(new InstalledAppxPackage(fullName, entry.GetValue("DisplayName") as string ?? string.Empty, location));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                // The current user cannot read this entry; skip it.
            }
        }

        return packages;
    }
}

/// <summary>
/// Maps installed Store apps, which <c>store installed</c> reports only by display name, to their local AppX package,
/// so the family name (and through the identity map, the product ID) can be recovered. Cached with a TTL.
/// </summary>
public sealed class InstalledAppxIndex
{
    private static readonly TimeSpan DefaultLifetime = TimeSpan.FromMinutes(5);

    private readonly IAppxPackageSource _source;
    private readonly TimeProvider _clock;
    private readonly TimeSpan _lifetime;
    private readonly Lock _lock = new();
    private readonly Func<string, string?> _resolveIndirect;

    // Guarded by _lock.
    private Snapshot? _snapshot;
    private DateTimeOffset _builtAt;

    /// <param name="resolveIndirect">Resolve <c>@{pacote?ms-resource://...}</c> para o texto localizado; padrão: SHLoadIndirectString.</param>
    public InstalledAppxIndex(
        IAppxPackageSource source,
        TimeProvider? clock = null,
        TimeSpan? lifetime = null,
        Func<string, string?>? resolveIndirect = null)
    {
        _resolveIndirect = resolveIndirect ?? AppxNative.LoadIndirectString;
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _clock = clock ?? TimeProvider.System;
        _lifetime = lifetime ?? DefaultLifetime;
    }

    /// <summary>Drops the cached snapshot so the next lookup re-reads the registry.</summary>
    public void Invalidate()
    {
        lock (_lock)
            _snapshot = null;
    }

    /// <summary>
    /// Finds the package behind a Store row: by package family name first, then by display name, preferring the
    /// package whose version matches <paramref name="versionHint"/>.
    /// </summary>
    public InstalledAppxPackage? Find(IEnumerable<string?> familyNames, string? displayName, string? versionHint)
    {
        Snapshot snapshot;
        lock (_lock)
        {
            snapshot = CurrentSnapshot();
        }

        foreach (string? family in familyNames)
        {
            if (family is { Length: > 0 } && snapshot.ByFamily.TryGetValue(family.Trim(), out var byFamily))
                return byFamily;
        }

        string key = NormalizeName(displayName);
        if (key.Length == 0 || !snapshot.ByDisplayName.TryGetValue(key, out var candidates))
            return null;

        return Choose(candidates, versionHint);
    }

    /// <summary>Lower-cased letters and digits only, so wrapped table cells and punctuation still match.</summary>
    public static string NormalizeName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var builder = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            if (char.IsLetterOrDigit(c))
                builder.Append(char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }

    private Snapshot CurrentSnapshot()
    {
        var now = _clock.GetUtcNow();
        if (_snapshot is null || now - _builtAt > _lifetime)
        {
            _snapshot = Build(LoadSafely());
            _builtAt = now;
        }

        return _snapshot;
    }

    private IReadOnlyList<InstalledAppxPackage> LoadSafely()
    {
        try
        {
            return _source.ReadPackages();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return [];
        }
    }

    private Snapshot Build(IReadOnlyList<InstalledAppxPackage> packages)
    {
        var snapshot = new Snapshot();
        foreach (var package in packages)
        {
            if (package.IsResourcePack || string.IsNullOrWhiteSpace(package.InstallLocation) || package.FamilyName.Length == 0)
                continue;

            snapshot.ByFamily.TryAdd(package.FamilyName, package);

            string raw = package.RawDisplayName.Trim();
            if (raw.Length == 0)
                continue;
            if (IsResourceReference(raw))
                raw = ResolveDisplayName(package) ?? string.Empty;
            if (raw.Length == 0)
                continue;

            string key = NormalizeName(raw);
            if (!snapshot.ByDisplayName.TryGetValue(key, out var list))
                snapshot.ByDisplayName[key] = list = [];
            list.Add(package);
        }

        return snapshot;
    }

    private static InstalledAppxPackage Choose(List<InstalledAppxPackage> candidates, string? versionHint)
    {
        if (candidates.Count == 1 || string.IsNullOrWhiteSpace(versionHint))
            return candidates[0];

        return candidates.FirstOrDefault(p => string.Equals(p.Version, versionHint.Trim(), StringComparison.OrdinalIgnoreCase))
               ?? candidates[0];
    }

    private string? ResolveDisplayName(InstalledAppxPackage package)
    {
        foreach (string candidate in BuildIndirectStringCandidates(package.FullName, package.RawDisplayName))
        {
            try
            {
                string? value = _resolveIndirect(candidate);
                if (!string.IsNullOrWhiteSpace(value) && !IsResourceReference(value))
                    return value.Trim();
            }
            catch (Exception ex) when (ex is COMException or ArgumentException or InvalidOperationException)
            {
                // Recurso ausente neste idioma: tenta o próximo formato.
            }
        }

        return null;
    }

    /// <summary>
    /// Monta as strings <c>@{NomeCompleto?ms-resource://...}</c> a tentar. Chave simples (<c>ms-resource:AppStoreName</c>) fica
    /// em <c>Resources</c>; chave com caminho é relativa à raiz do pacote; a outra forma vem em segundo porque os manifestos
    /// nem sempre seguem a convenção.
    /// </summary>
    public static IReadOnlyList<string> BuildIndirectStringCandidates(string fullName, string rawDisplayName)
    {
        string raw = rawDisplayName.Trim();
        if (raw.StartsWith("@{", StringComparison.Ordinal))
            return [raw];

        const string Scheme = "ms-resource:";
        if (!raw.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase) || fullName.Length == 0)
            return [];

        string name = fullName.Split('_')[0];
        string key = raw[Scheme.Length..];

        if (key.StartsWith("//", StringComparison.Ordinal))
            return [$"@{{{fullName}?{raw}}}"];
        if (key.StartsWith('/'))
            return [$"@{{{fullName}?ms-resource://{name}{key}}}"];
        if (key.Length == 0)
            return [];

        string inResources = $"@{{{fullName}?ms-resource://{name}/Resources/{key}}}";
        string fromRoot = $"@{{{fullName}?ms-resource://{name}/{key}}}";
        return key.Contains('/') ? [fromRoot, inResources] : [inResources, fromRoot];
    }

    private static bool IsResourceReference(string value) =>
        value.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)
        || value.StartsWith("@{", StringComparison.Ordinal);

    private sealed class Snapshot
    {
        public Dictionary<string, InstalledAppxPackage> ByFamily { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, List<InstalledAppxPackage>> ByDisplayName { get; } = new(StringComparer.Ordinal);
    }
}

internal static partial class AppxNative
{
    private const int BufferLength = 1024;

    internal static unsafe string? LoadIndirectString(string source)
    {
        if (!OperatingSystem.IsWindows())
            return null;

        char* buffer = stackalloc char[BufferLength];
        int hr = SHLoadIndirectString(source, buffer, BufferLength, 0);
        return hr == 0 ? new string(buffer) : null;
    }

    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial int SHLoadIndirectString(string pszSource, char* pszOutBuf, uint cchOutBuf, nint ppvReserved);
}
