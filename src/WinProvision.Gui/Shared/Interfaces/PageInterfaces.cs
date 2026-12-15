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

/// <summary>Página que expõe a caixa de busca global da janela principal.</summary>
public interface ISearchBoxPage
{
    string QueryBackup { get; set; }
    string SearchBoxPlaceholder { get; }
    void FocusPackageList();
    void FilterPackages();
}

/// <summary>Página que recebe a consulta enviada pela busca global da janela (Enter na barra superior).</summary>
public interface IGlobalSearchTarget
{
    void SubmitGlobalSearch(string query);
}

/// <summary>Página que hospeda o painel de detalhes lateral.</summary>
public interface IDetailsPaneHost
{
    bool CanToggleDetailsPane { get; }
    void ToggleDetailsPane();
}
