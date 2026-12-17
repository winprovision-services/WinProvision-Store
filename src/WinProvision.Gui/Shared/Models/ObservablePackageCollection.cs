// Porte adaptado de UniGetUI.Avalonia.ViewModels.Pages.ObservablePackageCollection — Copyright (c) 2025 Martí Climent — MIT License.
// Ver THIRD-PARTY-NOTICES.md (BLOCO-32a). Ordenação e seleção reescritas sobre PackageRow.
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;

namespace WinProvision.Gui.Shared.Models;

/// <summary>Lista observável de linhas visíveis, com ordenação, seleção em massa e estado geral da caixa de seleção.</summary>
public sealed class ObservablePackageCollection : ObservableCollection<PackageWrapper>
{
    public enum Sorter
    {
        Name,
        Id,
        Version,
        NewVersion,
        Source,
        DownloadSize,
        ReleaseDate,
        InstallerHost,
        Price,
        /// <summary>Mantém a ordem de chegada das linhas.</summary>
        Relevance,
    }

    private bool _ascending = true;

    /// <summary>Disparado quando qualquer caixa de seleção da lista muda.</summary>
    public event EventHandler? SelectionStateChanged;

    public Sorter CurrentSorter { get; private set; } = Sorter.Name;

    public bool SortAscending => _ascending;

    public void SortBy(Sorter sorter) => CurrentSorter = sorter;

    public void SetSortDirection(bool ascending) => _ascending = ascending;

    private static Func<PackageWrapper, string> KeyFor(Sorter sorter) => sorter switch
    {
        Sorter.Id => w => w.Package.Id,
        Sorter.Version => w => w.Package.Version,
        Sorter.NewVersion => w => w.Package.NewVersionString,
        Sorter.Source => w => w.Package.Source.Name,
        Sorter.ReleaseDate => w => w.Package.ReleaseDateSortKey,
        _ => w => w.Package.Name,
    };

    /// <summary>Comparador para a coluna do DataGrid (ordenação customizada por campo).</summary>
    public static System.Collections.IComparer GetColumnComparer(Sorter sorter, bool ascending)
    {
        var key = KeyFor(sorter);
        return Comparer<object?>.Create((a, b) =>
        {
            if (a is not PackageWrapper wa || b is not PackageWrapper wb) return 0;
            int result = StringComparer.CurrentCultureIgnoreCase.Compare(key(wa), key(wb));
            if (result == 0) result = string.CompareOrdinal(wa.Package.Id, wb.Package.Id);
            return ascending ? result : -result;
        });
    }

    /// <summary>Devolve os itens informados na ordem atual, sem alterar a coleção.</summary>
    public List<PackageWrapper> ApplyToList(IEnumerable<PackageWrapper> items)
    {
        if (CurrentSorter == Sorter.Relevance)
            return _ascending ? items.ToList() : items.Reverse().ToList();

        var comparer = StringComparer.CurrentCultureIgnoreCase;
        var key = KeyFor(CurrentSorter);

        var ordered = items.OrderBy(key, comparer).ThenBy(w => w.Package.Id, comparer);
        var list = ordered.ToList();
        if (!_ascending) list.Reverse();
        return list;
    }

    /// <summary>Remove os itens informados e acrescenta os novos, mantendo a ordem atual.</summary>
    public void ApplyChanges(IEnumerable<PackageWrapper> removed, IEnumerable<PackageWrapper> added)
    {
        foreach (var item in removed.ToList()) Remove(item);
        var merged = ApplyToList(this.Concat(added).Distinct());
        Clear();
        foreach (var item in merged) Add(item);
    }

    public List<PackageWrapper> GetCheckedPackages() => this.Where(w => w.IsChecked).ToList();

    /// <summary>Estado geral: <c>true</c> se todos marcados, <c>false</c> se nenhum, <c>null</c> se misto.</summary>
    public bool? GetSelectionState()
    {
        if (Count == 0) return false;
        int checkedCount = this.Count(w => w.IsChecked);
        if (checkedCount == 0) return false;
        return checkedCount == Count ? true : null;
    }

    public void SelectAll()
    {
        foreach (var item in this) item.IsChecked = true;
    }

    public void ClearSelection()
    {
        foreach (var item in this) item.IsChecked = false;
    }

    protected override void InsertItem(int index, PackageWrapper item)
    {
        base.InsertItem(index, item);
        item.CheckedChanged += OnItemCheckedChanged;
    }

    protected override void RemoveItem(int index)
    {
        var item = this[index];
        item.CheckedChanged -= OnItemCheckedChanged;
        base.RemoveItem(index);
    }

    protected override void SetItem(int index, PackageWrapper item)
    {
        this[index].CheckedChanged -= OnItemCheckedChanged;
        base.SetItem(index, item);
        item.CheckedChanged += OnItemCheckedChanged;
    }

    protected override void ClearItems()
    {
        foreach (var item in this) item.CheckedChanged -= OnItemCheckedChanged;
        base.ClearItems();
    }

    private void OnItemCheckedChanged(object? sender, EventArgs e) =>
        SelectionStateChanged?.Invoke(this, EventArgs.Empty);
}
