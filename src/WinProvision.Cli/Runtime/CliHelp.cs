namespace WinProvision.Cli.Runtime;

/// <summary>Texto de ajuda. A sintaxe segue docs/05-ESPECIFICACAO-CLI.md.</summary>
public static class CliHelp
{
    public const string Text = """
        winprovision — gerenciador de pacotes e provisionamento (winget / store.exe / Chocolatey)

        Pacotes:
          winprovision search <consulta> [--source winget|msstore|choco|all] [--exact] [--limit <n>] [--json]
          winprovision show <id> [--source <src>] [--versions] [--json]
          winprovision list [--source <src>] [--query <filtro>] [--json]          (alias: installed)
          winprovision updates [--source <src>] [--json]
          winprovision install <id> [--source <src>] [--version <v>] [--scope user|machine]
                       [--silent|--interactive] [--override <args>] [--force] [--json]
          winprovision upgrade [<id>|--all] [--source <src>] [--include-unknown] [--silent] [--json]   (alias: update)
          winprovision uninstall <id> [--source <src>] [--scope user|machine] [--silent] [--json]

        Fontes e bundles:
          winprovision source list [--provider winget|choco] [--json]
          winprovision source add --name <nome> --url <url> [--provider winget|choco]
          winprovision source remove --name <nome> [--provider winget|choco]
          winprovision source reset [--provider winget|choco] [--force]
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
          Tarefas: CheckUpdates, AutoUpdatePackages, SelfUpdate, CloudBackup, CleanupCache.

        Atualização do WinProvision (URL de releases em WINPROVISION_RELEASE_API ou config update.releaseApiUrl; SHA-256 obrigatório):
          winprovision self-update [--check|--apply] [--json]

        Backup (configurações, perfis e pacotes; o token do GitHub fica no DPAPI, nunca no backup):
          winprovision backup local push|pull|list|status [--file <caminho>] [--json]
          winprovision backup gist login [--pat] [--json]     (--pat lê o token da entrada padrão)
          winprovision backup gist logout|push|pull|list|status [--json]
          Login por navegador exige WINPROVISION_GITHUB_CLIENT_ID ou config backup.githubClientId (OAuth App com Device Flow).

        Distribuição LAN (protocolo LocalSend v2; envio e pull conferidos por SHA-256):
          winprovision lan peers [--json]                       (descobre peers por cerca de 3 s)
          winprovision lan serve [--dir <pasta>] [--port 53317] [--pin <pin>]   (Ctrl+C encerra)
          winprovision lan send <arquivo|pasta> --to <peer|ip[:porta]> [--pin <pin>] [--json]
          winprovision lan pull <arquivo|sha256> --from <peer|ip[:porta]> [--out <pasta>] [--pin <pin>] [--json]
          Cache LAN antes da internet nos downloads: winprovision config set lan.enabled true (desligado por padrão).

        Diagnóstico e motores:
          winprovision doctor [--json]
          winprovision logs list [--json]
          winprovision logs tail [--source app|interactive|setup-complete|first-logon|scheduler|winget|msstore|chocolatey|download] [--level debug|info|warning|error] [--lines <n>] [--json]
          winprovision logs clear [--source <log>]
          winprovision logs export <caminho.zip> [--json]
          winprovision bootstrap [all|winget|msstore|choco|tools] [--force]
          winprovision error <código-hex-ou-decimal>
          winprovision apply <perfil.json> --phase setup-complete|first-logon|interactive [--continue-on-error] [--json]

        Códigos de saída: 0 sucesso · 3010 sucesso com reinicialização · 1 falha · 2 sintaxe/argumento · 5 permissão · 130 cancelado.

        Fonte padrão de install/upgrade/uninstall sem --source: winget.

        """;
}
