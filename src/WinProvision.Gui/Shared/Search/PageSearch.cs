// Busca por página inspirada em UniGetUI.Avalonia (ISearchBoxPage) — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-88).
using WinProvision.Gui.Shared;

namespace WinProvision.Gui.Shared.Search;

/// <summary>
/// Busca de uma página: guarda a consulta dela e a entrega à função de filtro da própria página.
/// A caixa da barra de título só conhece <see cref="ISearchBoxPage"/>.
/// </summary>
public class PageSearch(string placeholder, Action<string> apply, Action<string>? submit = null) : ISearchBoxPage
{
    private string _query = "";

    public string SearchBoxPlaceholder => placeholder;

    public string SearchQuery
    {
        get => _query;
        set
        {
            if (_query == value)
                return;

            _query = value;
            apply(value.Trim());
        }
    }

    public event Action? SearchQueryChanged { add { } remove { } }

    public void SubmitSearch() => (submit ?? apply)(_query.Trim());

    /// <summary>Reaplica a consulta atual (o conteúdo da página mudou).</summary>
    protected void Reapply() => apply(_query.Trim());
}
