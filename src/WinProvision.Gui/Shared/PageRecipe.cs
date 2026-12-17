using Avalonia.Controls;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Shared;

/// <summary>
/// "Receita" de uma página de pacotes: só o que muda de uma página para outra. O layout é um só
/// (<see cref="AbstractPackagesPage"/>) e é ele quem monta os controles a partir daqui.
/// A receita é pedida no construtor da base: os campos da página só podem ser lidos dentro das lambdas.
/// </summary>
public sealed record PageRecipe
{
    /// <summary>Botão principal da barra e o menu ▾ ao lado dele.</summary>
    public required MainButtonRecipe MainButton { get; init; }

    /// <summary>Itens antes do botão "Recarregar".</summary>
    public IReadOnlyList<ToolbarItem> LeadingToolbar { get; init; } = [];

    /// <summary>Itens depois do botão "Recarregar".</summary>
    public IReadOnlyList<ToolbarItem> Toolbar { get; init; } = [];

    /// <summary>Menu de contexto de cada linha.</summary>
    public IReadOnlyList<RowMenuItem> RowMenu { get; init; } = [];

    /// <summary>Ação principal no pacote focado (Ctrl+Enter).</summary>
    public required Func<PackageRow, Task> RowAction { get; init; }

    /// <summary>Detalhes do pacote (Enter e duplo clique). Nulo = este pacote não tem detalhes.</summary>
    public required Func<PackageRow, PackageDetailsActions?> Details { get; init; }

    /// <summary>A página oferece o painel de detalhes lateral.</summary>
    public bool HasDetailsPane { get; init; }

    /// <summary>Opções da operação (Alt+Enter).</summary>
    public required Func<PackageRow, Task> Options { get; init; }
}

public sealed record MainButtonRecipe(string Icon, string Label, Func<Task> Run)
{
    public IReadOnlyList<MainMenuItem> Menu { get; init; } = [];
}

/// <summary>Item do menu ▾ do botão principal.</summary>
public sealed record MainMenuItem(string Label, Func<Task>? Run)
{
    public static MainMenuItem Separator { get; } = new("", null);
}

public sealed record ToolbarItem(string Icon, string Label)
{
    public static ToolbarItem Separator { get; } = new("", "");

    public Action? Run { get; init; }

    /// <summary>Botão que abre um menu ancorado nele (ganha a seta ▾). Usado no lugar de <see cref="Run"/>.</summary>
    public Action<Control>? OpenMenu { get; init; }

    /// <summary>Nulo = sempre habilitado.</summary>
    public Func<bool>? CanExecute { get; init; }

    public bool ShowLabel { get; init; } = true;
}

public sealed record RowMenuItem(string Label, string? Icon = null, Func<Task>? Run = null)
{
    public static RowMenuItem Separator { get; } = new("");

    /// <summary>Atalho mostrado à direita do rótulo.</summary>
    public string? Shortcut { get; init; }

    /// <summary>Habilitação conforme o pacote, avaliada ao abrir o menu.</summary>
    public Func<PackageRow, bool>? IsEnabled { get; init; }

    /// <summary>Habilitação que depende de consulta: o item fica desabilitado até a resposta chegar.</summary>
    public Func<PackageRow, Task<bool>>? IsEnabledAsync { get; init; }

    /// <summary>Rótulo que muda conforme o pacote.</summary>
    public Func<PackageRow, string>? LabelFor { get; init; }

    /// <summary>Motivo mostrado num item que nunca está disponível.</summary>
    public string? UnavailableReason { get; init; }

    public IReadOnlyList<RowMenuItem> Children { get; init; } = [];
}
