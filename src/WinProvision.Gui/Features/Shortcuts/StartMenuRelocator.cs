// Porte de StartMenuShortcutsDatabase do UniGetUI — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-120).
using System.Text;

namespace WinProvision.Gui.Features.Shortcuts;

/// <summary>
/// Move os atalhos que um pacote criou no Menu Iniciar para a pasta escolhida em uma regra. Só mexe em atalhos do
/// usuário (<c>Programas</c> do usuário), que pareçam do pacote e que nenhum outro pacote tenha reivindicado.
/// </summary>
public sealed class StartMenuRelocator(StartMenuFolderStore store, string? programsDirectory = null, Func<IReadOnlyList<string>>? scan = null)
{
    private const int MinimumMatchLength = 3;
    private const int ContainmentMatchLength = 6;

    private readonly string _programs = programsDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.Programs);

    private readonly Func<IReadOnlyList<string>> _scan = scan ?? (() =>
    [
        .. ShortcutWatcher.Scan(desktop: false, startMenu: true),
    ]);

    /// <summary>Pasta de destino de uma regra, ou <c>null</c> se não for uma subpasta simples de Programas.</summary>
    public string? ResolveTargetDirectory(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrEmpty(_programs))
            return null;

        var relative = folder.Trim().Replace('/', Path.DirectorySeparatorChar).Trim(Path.DirectorySeparatorChar);
        if (relative.Length == 0 || Path.IsPathRooted(relative) || relative.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            return null;
        if (relative.Split(Path.DirectorySeparatorChar).Any(segment => segment is "" or "." or ".."))
            return null;

        try
        {
            var resolved = Path.GetFullPath(Path.Combine(_programs, relative));
            return IsUnder(_programs, resolved) ? resolved : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>Pastas que já existem em Programas, como nomes relativos (o que uma regra guarda).</summary>
    public IReadOnlyList<string> ExistingFolders()
    {
        if (string.IsNullOrEmpty(_programs) || !Directory.Exists(_programs))
            return [];
        try
        {
            return [.. Directory.EnumerateDirectories(_programs, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
                .Select(directory => Path.GetRelativePath(_programs, directory))
                .OrderBy(folder => folder, StringComparer.CurrentCultureIgnoreCase)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// Depois de instalar ou atualizar: move para a pasta da regra os atalhos novos (ausentes em <paramref name="before"/>)
    /// que pareçam do pacote. Devolve quantos foram movidos.
    /// </summary>
    public int HandleNewShortcuts(string packageKey, string packageId, string packageName, IReadOnlySet<string> before)
    {
        ArgumentNullException.ThrowIfNull(before);
        var target = ResolveTargetDirectory(store.GetRule(packageKey));
        if (target is null)
            return 0;

        var identifiers = Identifiers(packageId, packageName);
        var moved = ReplayRelocations(packageKey, target);
        foreach (var shortcut in _scan())
        {
            if (before.Contains(shortcut) || IsUnder(target, shortcut) || !IsUnder(_programs, shortcut))
                continue;
            if (store.IsClaimedByOther(packageKey, shortcut) || !IsPlausible(shortcut, identifiers))
                continue;
            if (AnotherPackageMatchesBetter(packageKey, shortcut, identifiers))
                continue;
            if (Move(shortcut, Path.Combine(target, Path.GetFileName(shortcut)), overwrite: false) is { } final)
            {
                store.AddRelocation(packageKey, shortcut, final);
                moved++;
            }
        }

        return moved;
    }

    /// <summary>Atalhos soltos em Programas que parecem do pacote e ainda não foram movidos (para "aplicar agora").</summary>
    public IReadOnlyList<string> FindRelocatable(string packageKey, string packageId)
    {
        var target = ResolveTargetDirectory(store.GetRule(packageKey));
        var identifiers = Identifiers(packageId, null);
        if (identifiers.Count == 0)
            return [];

        var already = new HashSet<string>(store.RelocationsFor(packageKey).Select(item => item.Current), StringComparer.OrdinalIgnoreCase);
        return [.. _scan().Where(shortcut =>
            IsUnder(_programs, shortcut)
            && !already.Contains(shortcut)
            && !store.IsClaimedByOther(packageKey, shortcut)
            && (target is null || !IsUnder(target, shortcut))
            && IsPlausible(shortcut, identifiers)
            && !AnotherPackageMatchesBetter(packageKey, shortcut, identifiers))];
    }

    /// <summary>Move os atalhos dados para a pasta da regra. Devolve quantos foram movidos.</summary>
    public int ApplyRule(string packageKey, IEnumerable<string> shortcuts)
    {
        var target = ResolveTargetDirectory(store.GetRule(packageKey));
        if (target is null)
            return 0;

        var moved = 0;
        foreach (var shortcut in shortcuts)
        {
            if (!File.Exists(shortcut) || IsUnder(target, shortcut) || !IsUnder(_programs, shortcut))
                continue;
            if (Move(shortcut, Path.Combine(target, Path.GetFileName(shortcut)), overwrite: false) is { } final)
            {
                store.AddRelocation(packageKey, shortcut, final);
                moved++;
            }
        }

        return moved;
    }

    /// <summary>Ao desinstalar: exclui os atalhos movidos do pacote e esquece os registros. Devolve quantos excluiu.</summary>
    public int CleanupForPackage(string packageKey)
    {
        var deleted = 0;
        foreach (var (original, current) in store.RelocationsFor(packageKey))
        {
            if (File.Exists(current))
            {
                if (ShortcutWatcher.Delete([current]).Count > 0)
                    continue;
                deleted++;
                PruneEmptyDirectories(Path.GetDirectoryName(current));
            }

            store.RemoveRelocation(packageKey, original);
        }

        return deleted;
    }

    /// <summary>Nome do atalho depois de movido: mantém a extensão e recusa qualquer coisa que não seja nome de arquivo.</summary>
    public static string BuildFileName(string originalPath, string? newName)
    {
        var originalName = Path.GetFileName(originalPath);
        if (string.IsNullOrWhiteSpace(newName))
            return originalName;

        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string([.. newName.Trim().Where(character => !invalid.Contains(character))]).Trim(' ', '.');
        if (cleaned.Length == 0)
            return originalName;

        var extension = Path.GetExtension(originalName);
        return cleaned.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? cleaned : cleaned + extension;
    }

    private int ReplayRelocations(string packageKey, string target)
    {
        var moved = 0;
        foreach (var (original, current) in store.RelocationsFor(packageKey))
        {
            var destination = Path.Combine(target, Path.GetFileName(current));
            if (!File.Exists(original) || SamePath(original, destination))
                continue;
            if (Move(original, destination, overwrite: true) is { } final)
            {
                if (!SamePath(final, current))
                    store.AddRelocation(packageKey, original, final);
                moved++;
            }
        }

        return moved;
    }

    private string? Move(string from, string to, bool overwrite)
    {
        try
        {
            var directory = Path.GetDirectoryName(to);
            if (string.IsNullOrEmpty(directory))
                return null;
            Directory.CreateDirectory(directory);
            var final = overwrite ? to : FreeDestination(to);
            File.Move(from, final, overwrite);
            PruneEmptyDirectories(Path.GetDirectoryName(from));
            return final;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string FreeDestination(string destination)
    {
        if (!File.Exists(destination))
            return destination;

        var directory = Path.GetDirectoryName(destination) ?? "";
        var name = Path.GetFileNameWithoutExtension(destination);
        var extension = Path.GetExtension(destination);
        for (var suffix = 2; suffix < 100; suffix++)
        {
            var candidate = Path.Combine(directory, $"{name} ({suffix}){extension}");
            if (!File.Exists(candidate))
                return candidate;
        }

        return destination;
    }

    private void PruneEmptyDirectories(string? directory)
    {
        var current = directory;
        while (!string.IsNullOrEmpty(current) && Directory.Exists(current) && IsUnder(_programs, current))
        {
            try
            {
                if (new DirectoryInfo(current).Attributes.HasFlag(FileAttributes.ReparsePoint)
                    || Directory.EnumerateFileSystemEntries(current).Any())
                    return;
                var parent = Path.GetDirectoryName(current);
                Directory.Delete(current);
                current = parent;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return;
            }
        }
    }

    // ---- Correspondência entre o atalho e o pacote (regras do UniGetUI) ----

    private sealed class MatchText(string value, HashSet<int> boundaries)
    {
        public string Value { get; } = value;

        public HashSet<int> Boundaries { get; } = boundaries;
    }

    private static List<MatchText> Identifiers(string packageId, string? name)
    {
        var separator = packageId.IndexOf('\\');
        var id = separator >= 0 ? packageId[(separator + 1)..] : packageId;
        List<string> values = [id, id.Split('.')[^1], id.Split('/')[^1]];
        if (!string.IsNullOrWhiteSpace(name))
            values.Add(name);
        return [.. values.Select(BuildMatchText).Where(item => item.Value.Length >= MinimumMatchLength)];
    }

    private static MatchText BuildMatchText(string value)
    {
        var text = new StringBuilder(value.Length);
        HashSet<int> boundaries = [0];
        foreach (var character in value)
        {
            if (char.IsLetterOrDigit(character))
                text.Append(char.ToLowerInvariant(character));
            else
                boundaries.Add(text.Length);
        }

        boundaries.Add(text.Length);
        return new MatchText(text.ToString(), boundaries);
    }

    private bool IsPlausible(string shortcut, IReadOnlyList<MatchText> identifiers) => Distance(shortcut, identifiers) < int.MaxValue;

    private int Distance(string shortcut, IReadOnlyList<MatchText> identifiers)
    {
        var distance = int.MaxValue;
        foreach (var candidate in Candidates(shortcut))
        {
            foreach (var identifier in identifiers)
            {
                if (AreRelated(candidate, identifier))
                    distance = Math.Min(distance, Math.Abs(candidate.Value.Length - identifier.Value.Length));
            }
        }

        return distance;
    }

    private List<MatchText> Candidates(string shortcut)
    {
        List<string> names = [Path.GetFileNameWithoutExtension(shortcut)];
        var parent = Path.GetDirectoryName(shortcut);
        if (!string.IsNullOrEmpty(parent) && !SamePath(parent, _programs))
            names.Add(Path.GetFileName(parent));
        return [.. names.Select(BuildMatchText).Where(item => item.Value.Length >= MinimumMatchLength)];
    }

    private bool AnotherPackageMatchesBetter(string packageKey, string shortcut, IReadOnlyList<MatchText> identifiers)
    {
        var distance = Distance(shortcut, identifiers);
        if (distance == 0)
            return false;

        foreach (var other in store.Rules().Keys)
        {
            if (string.Equals(other, packageKey, StringComparison.OrdinalIgnoreCase))
                continue;
            if (Distance(shortcut, Identifiers(other, null)) < distance)
                return true;
        }

        return false;
    }

    private static bool AreRelated(MatchText candidate, MatchText identifier)
    {
        if (candidate.Value.Equals(identifier.Value, StringComparison.Ordinal))
            return true;
        if (StartsAtBoundary(candidate, identifier) || StartsAtBoundary(identifier, candidate))
            return true;
        if (Math.Min(candidate.Value.Length, identifier.Value.Length) < ContainmentMatchLength)
            return false;
        return ContainsAtBoundaries(candidate, identifier) || ContainsAtBoundaries(identifier, candidate);
    }

    private static bool StartsAtBoundary(MatchText text, MatchText part) =>
        text.Value.StartsWith(part.Value, StringComparison.Ordinal) && text.Boundaries.Contains(part.Value.Length);

    private static bool ContainsAtBoundaries(MatchText text, MatchText part)
    {
        for (var start = text.Value.IndexOf(part.Value, StringComparison.Ordinal);
             start >= 0;
             start = text.Value.IndexOf(part.Value, start + 1, StringComparison.Ordinal))
        {
            if (text.Boundaries.Contains(start) && text.Boundaries.Contains(start + part.Value.Length))
                return true;
        }

        return false;
    }

    private static bool IsUnder(string root, string path)
    {
        try
        {
            var normalizedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            var normalizedPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            return normalizedPath.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private static bool SamePath(string first, string second)
    {
        try
        {
            return string.Equals(
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(first)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(second)),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
