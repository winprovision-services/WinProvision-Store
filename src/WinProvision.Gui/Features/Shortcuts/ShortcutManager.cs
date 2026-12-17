// Comportamento de ManageShortcutsViewModel do UniGetUI — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-119).
namespace WinProvision.Gui.Features.Shortcuts;

public enum ShortcutKind
{
    Desktop,
    StartMenu,
}

/// <summary>Uma linha do diálogo "Gerenciar atalhos".</summary>
public sealed class ShortcutEntry(string path, ShortcutVerdict initial)
{
    public string Path { get; } = path;

    public string Name { get; } = System.IO.Path.GetFileNameWithoutExtension(path);

    public ShortcutVerdict Initial { get; } = initial;

    /// <summary>Marcado para excluir (agora e quando uma instalação criar o atalho de novo).</summary>
    public bool IsDeletable { get; set; } = initial is ShortcutVerdict.Delete;

    /// <summary>Tirar o atalho da lista: volta a "sem decisão" e será perguntado de novo.</summary>
    public bool Forgotten { get; set; }

    public bool ExistsOnDisk => File.Exists(Path);
}

/// <summary>Monta e aplica a lista do diálogo "Gerenciar atalhos", sem depender de interface.</summary>
public static class ShortcutManager
{
    /// <summary>
    /// Área de trabalho: todo atalho em disco mais os já decididos. Menu Iniciar: só os decididos, ou todos com
    /// <paramref name="showAll"/>. Decididos que sumiram do disco continuam na lista para poderem ser esquecidos.
    /// </summary>
    public static IReadOnlyList<ShortcutEntry> Build(
        ShortcutKind kind,
        ShortcutVerdictStore store,
        bool showAll = false,
        Func<bool, bool, IReadOnlyCollection<string>>? scan = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        scan ??= ShortcutWatcher.Scan;
        var desktop = kind is ShortcutKind.Desktop;
        var onDisk = scan(desktop, !desktop);
        var roots = Roots(kind);

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (desktop || showAll)
            paths.UnionWith(onDisk);
        paths.UnionWith(store.All().Keys.Where(path => IsUnder(path, roots, onDisk)));

        return [.. paths
            .Select(path => new ShortcutEntry(path, store.Get(path)))
            .OrderBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(entry => entry.Path, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Grava as decisões e exclui os marcados; devolve os que não puderam ser excluídos.</summary>
    public static IReadOnlyList<string> Apply(
        ShortcutVerdictStore store,
        IEnumerable<ShortcutEntry> entries,
        Func<IReadOnlyList<string>, IReadOnlyList<string>>? delete = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(entries);
        delete ??= ShortcutWatcher.Delete;
        List<(string, ShortcutVerdict)> changes = [];
        List<string> toDelete = [];
        foreach (var entry in entries)
        {
            if (entry.Forgotten)
            {
                changes.Add((entry.Path, ShortcutVerdict.Unknown));
                continue;
            }

            if (entry.IsDeletable)
            {
                changes.Add((entry.Path, ShortcutVerdict.Delete));
                if (entry.ExistsOnDisk)
                    toDelete.Add(entry.Path);
            }
            else if (entry.Initial is not ShortcutVerdict.Unknown || entry.IsDeletable != (entry.Initial is ShortcutVerdict.Delete))
            {
                // Já tinha decisão e o usuário desmarcou: passa a "manter". Quem nunca foi decidido e segue desmarcado fica como está.
                changes.Add((entry.Path, ShortcutVerdict.Maintain));
            }
        }

        store.SetMany(changes);
        return toDelete.Count == 0 ? [] : delete(toDelete);
    }

    private static string[] Roots(ShortcutKind kind) =>
        [.. (kind is ShortcutKind.Desktop
                ? new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory }
                : [Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu])
            .Select(Environment.GetFolderPath)
            .Where(folder => folder.Length > 0)
            .Select(folder => Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar)];

    private static bool IsUnder(string path, string[] roots, IReadOnlyCollection<string> onDisk) =>
        roots.Any(root => path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) || onDisk.Contains(path, StringComparer.OrdinalIgnoreCase);
}
