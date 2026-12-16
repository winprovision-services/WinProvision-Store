// Textos e ícones por tipo de operação. Comportamento portado do UniGetUI — Copyright (c) 2025 Martí Climent — MIT License.
using WinProvision.Orchestration;

namespace WinProvision.Gui.Features.History;

public static class OperationText
{
    public static string Kind(string action) => action switch
    {
        "install" => "Instalação",
        "upgrade" => "Atualização",
        "uninstall" => "Desinstalação",
        "download" => "Download",
        "source-add" => "Inclusão da fonte",
        "source-remove" => "Remoção da fonte",
        _ => action,
    };

    public static string Title(string action, string name) => $"{Kind(action)} de {name}";

    public static string Success(OperationRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.Action switch
        {
            "install" => $"{run.Description.Name} foi instalado com sucesso",
            "upgrade" => $"{run.Description.Name} foi atualizado com sucesso",
            "uninstall" => $"{run.Description.Name} foi desinstalado com sucesso",
            "download" => $"O instalador de {run.Description.Name} foi baixado",
            "source-add" => $"A fonte {run.Description.Name} foi adicionada",
            "source-remove" => $"A fonte {run.Description.Name} foi removida",
            _ => "Operação concluída",
        };
    }

    public static string Failure(OperationRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.Action switch
        {
            "install" => $"A instalação de {run.Description.Name} falhou",
            "upgrade" => $"A atualização de {run.Description.Name} falhou",
            "uninstall" => $"A desinstalação de {run.Description.Name} falhou",
            "download" => $"O download de {run.Description.Name} falhou",
            "source-add" => $"Não foi possível adicionar a fonte {run.Description.Name}",
            "source-remove" => $"Não foi possível remover a fonte {run.Description.Name}",
            _ => "A operação falhou",
        };
    }

    public static string Icon(string file) => $"avares://WinProvision.Gui/Assets/Icons/fluent/mcp/{file}";

    public static string IconPath(string action) => Icon(action switch
    {
        "install" => "arrow_import_20_regular.svg",
        "upgrade" => "arrow_sync_20_regular.svg",
        "uninstall" => "dismiss_16_regular.svg",
        "download" or "source-add" => "arrow_import_20_regular.svg",
        "source-remove" => "dismiss_16_regular.svg",
        _ => "history_20_regular.svg",
    });
}
