namespace WinProvision.Gui.Shared;

/// <summary>Páginas que reagem aos atalhos globais de teclado (Ctrl+F, Ctrl+R, Ctrl+A, Ctrl+I).</summary>
public interface IKeyboardShortcutListener
{
    void SearchTriggered();
    void ReloadTriggered();
    void SelectAllTriggered();
    void DetailsTriggered();
}

/// <summary>Páginas notificadas quando a navegação entra ou sai delas.</summary>
public interface IEnterLeaveListener
{
    void OnEnter();
    void OnLeave();
}

/// <summary>
/// Página pesquisável pela caixa da barra de título. Cada página guarda a própria consulta e decide o que fazer
/// com ela; o shell só troca o texto e o marcador de posição ao navegar (como no UniGetUI).
/// </summary>
public interface ISearchBoxPage
{
    string SearchBoxPlaceholder { get; }

    /// <summary>Consulta da página. Atribuir filtra enquanto se digita.</summary>
    string SearchQuery { get; set; }

    /// <summary>Enter ou botão de busca.</summary>
    void SubmitSearch();

    /// <summary>A própria página mudou a consulta (digitar na lista, por exemplo).</summary>
    event Action? SearchQueryChanged;
}

/// <summary>Página que hospeda o painel de detalhes lateral.</summary>
public interface IDetailsPaneHost
{
    bool CanToggleDetailsPane { get; }
    void ToggleDetailsPane();
}
