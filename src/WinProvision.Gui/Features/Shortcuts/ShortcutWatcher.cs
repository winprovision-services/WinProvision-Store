// Comportamento de DesktopShortcutsDatabase/StartMenuShortcutsDatabase do UniGetUI — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-82).
using WinProvision.Contracts.Settings;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Features.Shortcuts;

/// <summary>Compara os atalhos antes e depois de instalar ou atualizar e informa os novos.</summary>
public sealed class ShortcutWatcher(
    Func<Task<AppSettings?>> settings,
    Action<IReadOnlyList<string>> created,
    Func<bool, bool, IReadOnlyCollection<string>>? scan = null,
    ShortcutVerdictStore? verdicts = null,
    StartMenuRelocator? relocator = null,
    StartMenuFolderStore? folders = null)
{
    private readonly Func<bool, bool, IReadOnlyCollection<string>> _scan = scan ?? Scan;

    public void Track(OperationRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var key = StartMenuFolderStore.KeyFor(run.Identity.ProviderId, run.Identity.PackageId);
        if (run.Action is "uninstall")
        {
            // Os atalhos que movemos para a pasta da regra saem junto com o programa.
            void OnUninstall(OperationRun changed)
            {
                if (!changed.IsFinished)
                    return;
                run.Changed -= OnUninstall;
                if (changed.State == OperationRunState.Succeeded)
                    relocator?.CleanupForPackage(key);
            }

            run.Changed += OnUninstall;
            return;
        }

        if (run.Action is not ("install" or "upgrade"))
            return;

        HashSet<string>? before = null;
        void OnChanged(OperationRun changed)
        {
            if (changed.State == OperationRunState.Running)
            {
                // Antes de o trabalho começar: as pastas são lidas inteiras, sem esperar as preferências.
                before ??= new HashSet<string>(_scan(true, true), StringComparer.OrdinalIgnoreCase);
            }
            else if (changed.IsFinished)
            {
                run.Changed -= OnChanged;
                if (changed.State == OperationRunState.Succeeded && before is not null)
                    _ = ReportAsync(before, key, run.Identity.PackageId);
            }
        }

        run.Changed += OnChanged;
    }

    /// <summary>Exclui os atalhos e devolve os que não puderam ser excluídos.</summary>
    public static IReadOnlyList<string> Delete(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var failed = new List<string>();
        foreach (var path in paths)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failed.Add(path);
            }
        }

        return failed;
    }

    private async Task ReportAsync(IReadOnlySet<string> before, string packageKey, string packageId)
    {
        // A regra de pasta vem primeiro: o que ela mover não é mais perguntado nem excluído por ser "novo".
        relocator?.HandleNewShortcuts(packageKey, packageId, "", before);
        var relocated = folders is null
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(folders.AllRelocated(), StringComparer.OrdinalIgnoreCase);
        if (relocated.Count > 0)
            before = new HashSet<string>(before.Concat(relocated), StringComparer.OrdinalIgnoreCase);

        var current = await settings();
        if (current is null || !(current.AskDeleteDesktopShortcuts || current.AskDeleteStartMenuShortcuts))
            return;

        List<string> toDelete = [];
        List<string> toAsk = [];
        if (current.AskDeleteDesktopShortcuts)
        {
            var (delete, ask) = Decide(_scan(true, false), before, verdicts, current.RemoveAllDesktopShortcuts);
            toDelete.AddRange(delete);
            toAsk.AddRange(ask);
        }

        if (current.AskDeleteStartMenuShortcuts)
        {
            var (delete, ask) = Decide(_scan(false, true), before, verdicts, autoDelete: false);
            toDelete.AddRange(delete);
            toAsk.AddRange(ask);
        }

        if (toDelete.Count > 0)
            Delete(toDelete);
        if (toAsk.Count > 0)
            created(toAsk);
    }

    /// <summary>
    /// Regra do UniGetUI: "manter" nunca exclui; "excluir" exclui sempre (mesmo atalho antigo); sem decisão, só atalhos
    /// criados pela operação contam, e são excluídos de uma vez com <paramref name="autoDelete"/> ou perguntados.
    /// </summary>
    public static (IReadOnlyList<string> Delete, IReadOnlyList<string> Ask) Decide(
        IEnumerable<string> current,
        IReadOnlySet<string> before,
        ShortcutVerdictStore? verdicts,
        bool autoDelete)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(before);
        List<string> delete = [];
        List<string> ask = [];
        foreach (var path in current)
        {
            switch (verdicts?.Get(path) ?? ShortcutVerdict.Unknown)
            {
                case ShortcutVerdict.Maintain:
                    break;
                case ShortcutVerdict.Delete:
                    delete.Add(path);
                    break;
                default:
                    if (before.Contains(path))
                        break;
                    if (autoDelete)
                    {
                        verdicts?.Set(path, ShortcutVerdict.Delete);
                        delete.Add(path);
                    }
                    else
                    {
                        ask.Add(path);
                    }

                    break;
            }
        }

        return (delete, ask);
    }

    public static List<string> Scan(bool desktop, bool startMenu)
    {
        List<Environment.SpecialFolder> folders = [];
        if (desktop)
            folders.AddRange([Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory]);
        if (startMenu)
            folders.AddRange([Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu]);

        var found = new List<string>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        foreach (var folder in folders.Select(Environment.GetFolderPath).Where(Directory.Exists))
        {
            found.AddRange(Directory.EnumerateFiles(folder, "*.lnk", options));
            found.AddRange(Directory.EnumerateFiles(folder, "*.url", options));
        }

        return found;
    }
}
