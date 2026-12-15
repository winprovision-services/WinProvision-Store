// Porte adaptado de UniGetUI.PackageEngine.Classes.Packages.Classes.IgnoredUpdatesDatabase — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
// O armazenamento fica em WinProvision.Core (a CLI também respeita as regras); aqui só a ponte com PackageRow.
using WinProvision.Core.Storage;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Features.Updates;

public static class IgnoredUpdatesRowExtensions
{
    public static bool IsIgnored(this IgnoredUpdatesStore store, PackageRow row) =>
        row.NewVersion is not null && store.IsIgnored(row.RowKey, row.NewVersionString);

    /// <summary>Ignora todas as atualizações dos pacotes.</summary>
    public static void Ignore(this IgnoredUpdatesStore store, IEnumerable<PackageRow> rows) =>
        store.Set(rows.Select(row => Entry(row, IgnoredUpdatesStore.AllVersions)));

    /// <summary>Ignora só a versão nova atual; a próxima volta a aparecer.</summary>
    public static void SkipVersion(this IgnoredUpdatesStore store, PackageRow row) =>
        store.Set([Entry(row, row.NewVersionString)]);

    /// <summary>Esconde as atualizações do pacote pelos próximos <paramref name="days"/> dias.</summary>
    public static void Pause(this IgnoredUpdatesStore store, PackageRow row, int days) =>
        store.Set([Entry(row, store.PauseRule(days))]);

    private static IgnoredUpdate Entry(PackageRow row, string rule) =>
        new(row.RowKey, row.Name, row.Id, row.Source.AsString_DisplayName, rule);
}
