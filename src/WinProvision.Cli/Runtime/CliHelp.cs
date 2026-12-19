namespace WinProvision.Cli.Runtime;

/// <summary>Texto de ajuda. A sintaxe segue docs/05-ESPECIFICACAO-CLI.md.</summary>
public static class CliHelp
{
    public const string Text = """
        winprovision — gerenciador de pacotes e provisionamento (winget / store.exe / Chocolatey)

        Pacotes:
          winprovision search <consulta> [--source winget|msstore|choco|winps|pwsh|all] [--exact] [--limit <n>] [--json]
          winprovision show <id> [--source <src>] [--versions] [--json]
          winprovision list [--source <src>] [--query <filtro>] [--json]          (alias: installed)
          winprovision updates [--source <src>] [--json]
          winprovision install <id> [--source <src>] [--version <v>] [--scope user|machine]
                       [--silent|--interactive] [--override <args>] [--force] [--json]
          winprovision upgrade [<id>|--all] [--source <src>] [--include-unknown] [--silent] [--json]   (alias: update)
          winprovision uninstall <id> [--source <src>] [--scope user|machine] [--silent] [--json]

        Fontes e bundles:
          winprovision source list [--provider winget|choco|winps|pwsh] [--json]
          winprovision source add --name <nome> --url <url> [--provider winget|choco|winps|pwsh]
          winprovision source remove --name <nome> [--provider winget|choco|winps|pwsh]
          winprovision source reset [--provider winget|choco|winps|pwsh] [--force]
          winprovision export <caminho.json|.ubundle> [--source <src>] [--include-versions]
          winprovision import <caminho.json|.ubundle> [--ignore-unavailable] [--ignore-versions]

        Configurações (settings.json em %LOCALAPPDATA%\WinProvision):
          winprovision config list [--json]
          winprovision config get <chave> [--json]
          winprovision config set <chave> <valor>
          winprovision config reset
          winprovision config export <caminho.json>
          winprovision config import <caminho.json>

        Agendamento (Agendador de Tarefas do Windows, sem processo residente):
          winprovision schedule list [--json]
          winprovision schedule enable <tarefa> [--interval <horas>] [--json]
          winprovision schedule disable <tarefa> [--json]
          winprovision schedule status [<tarefa>] [--json]
          winprovision schedule run <tarefa> [--background] [--json]
          Tarefas: CheckUpdates, AutoUpdatePackages, SelfUpdate, CloudBackup, CleanupCache, LocalBackup.

        Atualização do WinProvision (URL de releases em WINPROVISION_RELEASE_API ou config update.releaseApiUrl; SHA-256 obrigatório):
          winprovision self-update [--check|--apply] [--json]

        Backup local e em até 3 Gists secretos (o login do GitHub fica no DPAPI):
          winprovision backup local push|list|status [--json]
          winprovision backup gist login|logout|list|status [--json]
          winprovision backup gist push [--slot <1-3> | --name <nome>] [--json]
          winprovision backup gist pull|delete --slot <1-3> [--json]
          O login abre o navegador (OAuth do GitHub).

        Distribuição LAN (protocolo LocalSend v2; envio e pull conferidos por SHA-256):
          winprovision lan peers [--json]                       (descobre peers por cerca de 3 s)
          winprovision lan serve [--dir <pasta>] [--port 53317] [--pin <pin>]   (Ctrl+C encerra)
          winprovision lan send <arquivo|pasta> --to <peer|ip[:porta]> [--pin <pin>] [--json]
          winprovision lan pull <arquivo|sha256> --from <peer|ip[:porta]> [--out <pasta>] [--pin <pin>] [--json]
          Cache LAN antes da internet nos downloads: winprovision config set lan.enabled true (desligado por padrão).

        Office (Office Deployment Tool oficial da Microsoft):
          winprovision office install --product <id> [opções] [--json]
          winprovision office download --product <id> --out <pasta> [opções] [--json]
          winprovision office export-xml --product <id> --out <arquivo.xml> [opções]
          Opções: [--arch 64|32] [--channel <c>] [--lang pt-br,en-us,MatchOS] [--exclude <app1,app2>] [--remove-msi] [--no-updates]
          Produtos: O365ProPlusRetail, ProPlus2024Volume, ProPlus2021Volume, HomeBusiness2024Retail, VisioPro2024Volume, ProjectPro2024Volume.
          Apps: Word, Excel, PowerPoint, Outlook, OneNote, Access, Publisher, Teams, OneDrive.
          install e download exigem --odt-url <https> --odt-sha256 <hash> (ou WINPROVISION_ODT_URL e WINPROVISION_ODT_SHA256).

        Diagnóstico e motores:
          winprovision doctor [--json]
          winprovision logs list [--json]
          winprovision logs tail [--source app|interactive|setup-complete|first-logon|scheduler|winget|msstore|chocolatey|winps|pwsh|download] [--level debug|info|warning|error] [--lines <n>] [--json]
          winprovision logs clear [--source <log>]
          winprovision logs export <caminho.zip> [--json]
          winprovision bootstrap [all|winget|msstore|choco|winps|pwsh|tools] [--force]
          winprovision error <código-hex-ou-decimal>
          winprovision apply <perfil.json> --phase setup-complete|first-logon|interactive [--continue-on-error] [--json]

        Códigos de saída: 0 sucesso · 3010 sucesso com reinicialização · 1 falha · 2 sintaxe/argumento · 5 permissão · 130 cancelado.

        Fonte padrão de install/upgrade/uninstall sem --source: winget.

        """;
}
