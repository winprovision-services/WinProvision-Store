using System.Globalization;
using WinProvision.Contracts.Diagnostics;
using WinProvision.Platform.Scheduler;
using WinProvision.Providers.Provisioning.Office;

namespace WinProvision.Cli.Parsing;

/// <summary>Erro de sintaxe ou de argumento. A CLI termina com o código de saída <c>2</c>.</summary>
public sealed class CliUsageException(string message) : Exception(message);

/// <summary>Linha de comando já validada: verbo canônico, subcomando, posicionais e opções.</summary>
public sealed record CliArguments(
    string Verb,
    string? Subcommand,
    IReadOnlyList<string> Positionals,
    IReadOnlyDictionary<string, string?> Options,
    bool ShowHelp = false)
{
    public static CliArguments Help { get; } =
        new(string.Empty, null, [], new Dictionary<string, string?>(), ShowHelp: true);

    public bool Has(string option) => Options.ContainsKey(option);

    public string? Value(string option) => Options.TryGetValue(option, out var value) ? value : null;

    public string? Positional(int index) => index < Positionals.Count ? Positionals[index] : null;
}

/// <summary>
/// Parser de linha de comando sem reflexão, no estilo <c>winget</c> / <c>store.exe</c>.
/// Aceita <c>--opcao valor</c> e <c>--opcao=valor</c>. Valida verbo, opções permitidas por verbo, aridade e valores.
/// </summary>
public static class CliParser
{
    public const int MaxLimit = 1000;

    private static readonly Dictionary<string, string> VerbAliases = new(StringComparer.Ordinal)
    {
        ["installed"] = "list",
        ["update"] = "upgrade",
    };

    private static readonly HashSet<string> ValueOptions = new(StringComparer.Ordinal)
    {
        "source", "query", "limit", "version", "scope", "override", "provider", "name", "url", "phase", "level", "lines",
        "interval", "file", "to", "from", "out", "dir", "port", "pin",
        "product", "arch", "channel", "lang", "exclude", "odt-url", "odt-sha256", "slot",
    };

    private static readonly HashSet<string> FlagOptions = new(StringComparer.Ordinal)
    {
        "exact", "versions", "json", "all", "include-unknown", "silent", "interactive", "force",
        "include-versions", "ignore-unavailable", "ignore-versions", "continue-on-error", "background",
        "check", "apply", "pat", "remove-msi", "no-updates",
    };

    private static readonly Dictionary<string, string[]> AllowedOptions = new(StringComparer.Ordinal)
    {
        ["search"] = ["source", "exact", "limit", "json"],
        ["show"] = ["source", "versions", "json"],
        ["list"] = ["source", "query", "json"],
        ["updates"] = ["source", "json"],
        ["install"] = ["source", "version", "scope", "silent", "interactive", "override", "force", "json"],
        ["upgrade"] = ["source", "all", "include-unknown", "silent", "json"],
        ["uninstall"] = ["source", "scope", "silent", "json"],
        ["source"] = ["provider", "name", "url", "force", "json"],
        ["export"] = ["source", "include-versions"],
        ["import"] = ["ignore-unavailable", "ignore-versions"],
        ["doctor"] = ["json"],
        ["bootstrap"] = ["force", "json"],
        ["error"] = [],
        ["apply"] = ["phase", "continue-on-error", "json"],
        ["config"] = ["json"],
        ["logs"] = ["source", "level", "lines", "json"],
        ["schedule"] = ["interval", "background", "json"],
        ["self-update"] = ["check", "apply", "json"],
        ["backup"] = ["name", "slot", "json"],
        ["lan"] = ["to", "from", "out", "dir", "port", "pin", "json"],
        ["office"] = ["product", "arch", "channel", "lang", "exclude", "remove-msi", "no-updates", "out", "odt-url", "odt-sha256", "json"],
    };

    private static readonly string[] LogLevelValues = ["debug", "info", "warning", "error"];
    private static readonly string[] LogActions = ["list", "tail", "clear", "export"];
    private static readonly string[] SourceValues = ["winget", "msstore", "choco", "winps", "pwsh", "all"];
    private static readonly string[] SourceManagementValues = ["winget", "choco", "winps", "pwsh"];
    private static readonly string[] ScopeValues = ["user", "machine"];
    private static readonly string[] PhaseValues = ["setup-complete", "first-logon", "interactive"];
    private static readonly string[] BootstrapTargets = ["all", "winget", "msstore", "choco", "winps", "pwsh", "tools"];
    private static readonly string[] SourceActions = ["list", "add", "remove", "reset"];
    private static readonly string[] LocalBackupActions = ["push", "list", "status"];
    private static readonly string[] GistBackupActions = ["login", "logout", "push", "pull", "delete", "list", "status"];

    public static CliArguments Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        var positionals = new List<string>();
        var options = new Dictionary<string, string?>(StringComparer.Ordinal);

        for (var i = 0; i < args.Count; i++)
        {
            var token = args[i];
            if (token is "-h" or "--help")
                return CliArguments.Help;

            if (!token.StartsWith("--", StringComparison.Ordinal))
            {
                positionals.Add(token);
                continue;
            }

            var body = token[2..];
            string? inline = null;
            var equals = body.IndexOf('=', StringComparison.Ordinal);
            if (equals >= 0)
            {
                inline = body[(equals + 1)..];
                body = body[..equals];
            }

            if (body == "help")
                return CliArguments.Help;

            if (ValueOptions.Contains(body))
            {
                string value;
                if (inline is not null)
                {
                    value = inline;
                }
                else if (i + 1 < args.Count)
                {
                    value = args[++i];
                }
                else
                {
                    throw new CliUsageException($"a opção --{body} exige um valor.");
                }

                if (string.IsNullOrWhiteSpace(value))
                    throw new CliUsageException($"a opção --{body} não pode ficar vazia.");

                options[body] = value;
            }
            else if (FlagOptions.Contains(body))
            {
                if (inline is not null)
                    throw new CliUsageException($"a opção --{body} não recebe valor.");

                options[body] = null;
            }
            else
            {
                throw new CliUsageException($"opção desconhecida: --{body}.");
            }
        }

        if (positionals.Count == 0)
            throw new CliUsageException("informe um comando. Use 'winprovision --help' para ver a lista.");

        var verb = positionals[0];
        if (VerbAliases.TryGetValue(verb, out var canonical))
            verb = canonical;

        if (!AllowedOptions.TryGetValue(verb, out var allowed))
            throw new CliUsageException($"comando desconhecido: '{positionals[0]}'.");

        foreach (var name in options.Keys)
        {
            if (Array.IndexOf(allowed, name) < 0)
                throw new CliUsageException($"a opção --{name} não se aplica a '{verb}'.");
        }

        if (options.ContainsKey("silent") && options.ContainsKey("interactive"))
            throw new CliUsageException("use --silent ou --interactive, não os dois.");

        ValidateOptionValues(verb, options);

        var rest = positionals.Skip(1).ToList();
        string? subcommand = null;
        if (verb == "source")
        {
            if (rest.Count == 0)
                throw new CliUsageException("informe a ação de fonte: list, add, remove ou reset.");

            subcommand = rest[0];
            rest.RemoveAt(0);
            if (Array.IndexOf(SourceActions, subcommand) < 0)
                throw new CliUsageException($"ação de fonte desconhecida: '{subcommand}'.");

            if (subcommand is "add" or "remove" && !options.ContainsKey("name"))
                throw new CliUsageException($"'source {subcommand}' exige --name.");

            if (subcommand == "add" && !options.ContainsKey("url"))
                throw new CliUsageException("'source add' exige --url.");
        }

        if (verb == "logs")
        {
            if (rest.Count == 0)
                throw new CliUsageException("informe a ação de logs: list, tail, clear ou export.");

            subcommand = rest[0];
            rest.RemoveAt(0);
            if (Array.IndexOf(LogActions, subcommand) < 0)
                throw new CliUsageException($"ação de logs desconhecida: '{subcommand}'. Use list, tail, clear ou export.");

            if (subcommand == "export")
                Exactly("logs export", rest, 1, "<caminho.zip>");
            else
                Exactly($"logs {subcommand}", rest, 0, string.Empty);

            ValidateLogsAction(subcommand, options);
        }

        if (verb == "config")
        {
            if (rest.Count == 0)
                throw new CliUsageException("informe a ação de configuração: list, get, set, reset, export ou import.");

            subcommand = rest[0];
            rest.RemoveAt(0);
            switch (subcommand)
            {
                case "list":
                case "reset":
                    Exactly($"config {subcommand}", rest, 0, string.Empty);
                    break;
                case "get":
                    Exactly($"config {subcommand}", rest, 1, "<chave>");
                    break;
                case "set":
                    Exactly($"config {subcommand}", rest, 2, "<chave> <valor>");
                    break;
                case "export":
                case "import":
                    Exactly($"config {subcommand}", rest, 1, "<caminho>");
                    break;
                default:
                    throw new CliUsageException($"ação de configuração desconhecida: '{subcommand}'. Use list, get, set, reset, export ou import.");
            }
        }

        if (verb == "schedule")
        {
            if (rest.Count == 0)
                throw new CliUsageException("informe a ação de agendamento: list, enable, disable, status ou run.");

            subcommand = rest[0];
            rest.RemoveAt(0);
            switch (subcommand)
            {
                case "list":
                    Exactly("schedule list", rest, 0, string.Empty);
                    break;
                case "status":
                    if (rest.Count > 1)
                        throw new CliUsageException($"argumentos inesperados para 'schedule status': {string.Join(' ', rest.Skip(1))}.");

                    if (rest.Count == 1)
                        RequireMaintenanceTask(rest[0]);
                    break;
                case "enable":
                case "disable":
                case "run":
                    Exactly($"schedule {subcommand}", rest, 1, "<tarefa>");
                    RequireMaintenanceTask(rest[0]);
                    break;
                default:
                    throw new CliUsageException($"ação de agendamento desconhecida: '{subcommand}'. Use list, enable, disable, status ou run.");
            }

            if (options.ContainsKey("background") && subcommand != "run")
                throw new CliUsageException("--background só se aplica a 'schedule run'.");

            if (options.ContainsKey("interval") && subcommand != "enable")
                throw new CliUsageException("--interval só se aplica a 'schedule enable'.");

            if (options.TryGetValue("interval", out var interval)
                && (!int.TryParse(interval, NumberStyles.None, CultureInfo.InvariantCulture, out var hours) || hours is < 1 or > 720))
            {
                throw new CliUsageException("--interval deve ser um número de horas entre 1 e 720.");
            }
        }

        if (verb == "backup")
        {
            if (rest.Count < 2)
                throw new CliUsageException("informe o destino e a ação: backup local|gist <ação>.");

            var target = rest[0];
            var action = rest[1];
            rest.RemoveRange(0, 2);
            var actions = target switch
            {
                "local" => LocalBackupActions,
                "gist" => GistBackupActions,
                _ => throw new CliUsageException($"destino de backup desconhecido: '{target}'. Use local ou gist."),
            };
            if (Array.IndexOf(actions, action) < 0)
                throw new CliUsageException($"ação '{action}' indisponível para 'backup {target}'. Use {string.Join(", ", actions)}.");

            subcommand = $"{target} {action}";
            if (options.ContainsKey("name") && subcommand != "gist push")
                throw new CliUsageException("--name só se aplica a 'backup gist push'.");

            if (options.TryGetValue("slot", out var slot))
            {
                if (subcommand is not ("gist push" or "gist pull" or "gist delete"))
                    throw new CliUsageException("--slot só se aplica a 'backup gist push|pull|delete'.");
                if (slot is not ("1" or "2" or "3"))
                    throw new CliUsageException("--slot deve ser 1, 2 ou 3.");
                if (options.ContainsKey("name"))
                    throw new CliUsageException("use --name (novo backup) ou --slot (backup existente), não os dois.");
            }
            else if (subcommand is "gist pull" or "gist delete")
            {
                throw new CliUsageException($"'backup {subcommand}' exige --slot.");
            }

            if (rest.Count > 0)
                throw new CliUsageException($"argumentos inesperados para 'backup {subcommand}': {string.Join(' ', rest)}.");
        }

        if (verb == "lan")
        {
            if (rest.Count == 0)
                throw new CliUsageException("informe a ação de LAN: peers, serve, send ou pull.");

            subcommand = rest[0];
            rest.RemoveAt(0);
            switch (subcommand)
            {
                case "peers":
                case "serve":
                    Exactly($"lan {subcommand}", rest, 0, string.Empty);
                    break;
                case "send":
                    Exactly("lan send", rest, 1, "<arquivo|pasta>");
                    if (!options.ContainsKey("to"))
                        throw new CliUsageException("'lan send' exige --to <peer|ip>.");
                    break;
                case "pull":
                    Exactly("lan pull", rest, 1, "<arquivo|sha256>");
                    if (!options.ContainsKey("from"))
                        throw new CliUsageException("'lan pull' exige --from <peer|ip>.");
                    break;
                default:
                    throw new CliUsageException($"ação de LAN desconhecida: '{subcommand}'. Use peers, serve, send ou pull.");
            }

            RejectOptionOutside(options, "to", subcommand == "send", subcommand);
            RejectOptionOutside(options, "from", subcommand == "pull", subcommand);
            RejectOptionOutside(options, "out", subcommand == "pull", subcommand);
            RejectOptionOutside(options, "dir", subcommand == "serve", subcommand);
            RejectOptionOutside(options, "port", subcommand == "serve", subcommand);
            RejectOptionOutside(options, "pin", subcommand != "peers", subcommand);

            if (options.TryGetValue("port", out var port)
                && (!int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out var portNumber) || portNumber is < 1 or > 65535))
            {
                throw new CliUsageException("--port deve ser um número entre 1 e 65535.");
            }

            if (options.TryGetValue("pin", out var pin) && pin is { Length: < 4 or > 16 })
                throw new CliUsageException("--pin deve ter entre 4 e 16 caracteres.");
        }

        if (verb == "office")
        {
            if (rest.Count == 0)
                throw new CliUsageException("informe a ação do Office: install, download ou export-xml.");

            subcommand = rest[0];
            rest.RemoveAt(0);
            if (subcommand is not ("install" or "download" or "export-xml"))
                throw new CliUsageException($"ação do Office desconhecida: '{subcommand}'. Use install, download ou export-xml.");

            Exactly($"office {subcommand}", rest, 0, string.Empty);

            if (!options.ContainsKey("product"))
                throw new CliUsageException($"'office {subcommand}' exige --product <id>.");

            if (subcommand == "install" && options.ContainsKey("out"))
                throw new CliUsageException("--out não se aplica a 'office install'.");

            if (subcommand != "install" && !options.ContainsKey("out"))
                throw new CliUsageException($"'office {subcommand}' exige --out.");

            if (subcommand == "export-xml" && (options.ContainsKey("odt-url") || options.ContainsKey("odt-sha256")))
                throw new CliUsageException("'office export-xml' não baixa o ODT: remova --odt-url e --odt-sha256.");

            if (options.TryGetValue("arch", out var arch))
                RequireOneOf("--arch", arch, ["64", "32"]);

            RequireList(options, "lang", OfficeCatalog.Languages, strict: false);
            RequireList(options, "exclude", OfficeCatalog.Apps, strict: true);
        }

        if (verb == "self-update" && options.ContainsKey("check") && options.ContainsKey("apply"))
            throw new CliUsageException("--check e --apply são mutuamente exclusivos.");

        // 'schedule', 'backup', 'lan' e 'config'/'logs' validam a aridade por ação acima.
        if (verb is not ("schedule" or "backup" or "lan" or "office"))
            ValidateArity(verb, rest, options);

        return new CliArguments(verb, subcommand, rest.AsReadOnly(), options);
    }

    /// <summary>Valida uma lista separada por vírgulas. <paramref name="strict"/> restringe aos valores conhecidos.</summary>
    private static void RequireList(Dictionary<string, string?> options, string name, IReadOnlyList<string> known, bool strict)
    {
        if (!options.TryGetValue(name, out var value))
            return;

        var items = SplitList(value!);
        if (items.Length == 0)
            throw new CliUsageException($"a opção --{name} não pode ficar vazia.");

        if (!strict)
            return;

        foreach (var item in items)
        {
            if (!known.Contains(item, StringComparer.OrdinalIgnoreCase))
                throw new CliUsageException($"valor inválido para --{name}: '{item}'. Valores aceitos: {string.Join(", ", known)}.");
        }
    }

    public static string[] SplitList(string value) =>
        value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static void RequireMaintenanceTask(string name)
    {
        if (!MaintenanceTaskNames.TryParse(name, out _))
        {
            throw new CliUsageException(
                $"tarefa desconhecida: '{name}'. Use {string.Join(", ", MaintenanceTaskNames.All.Select(MaintenanceTaskNames.Name))}.");
        }
    }

    private static void ValidateOptionValues(string verb, Dictionary<string, string?> options)
    {
        foreach (var name in new[] { "limit", "lines" })
        {
            if (options.TryGetValue(name, out var count)
                && (!int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed is < 1 or > MaxLimit))
            {
                throw new CliUsageException($"--{name} deve ser um número entre 1 e {MaxLimit}.");
            }
        }

        // --source de 'logs' nomeia um arquivo de log; nos demais verbos nomeia um provedor de pacotes.
        if (verb == "logs")
        {
            if (options.TryGetValue("source", out var logSource))
                RequireOneOf("--source", logSource, LogSources.Known);

            if (options.TryGetValue("level", out var level))
                RequireOneOf("--level", level, LogLevelValues);

            return;
        }

        if (options.TryGetValue("source", out var source))
            RequireOneOf("--source", source, SourceValues);

        if (options.TryGetValue("provider", out var provider))
            RequireOneOf("--provider", provider, SourceManagementValues);

        if (options.TryGetValue("scope", out var scope))
            RequireOneOf("--scope", scope, ScopeValues);

        if (options.TryGetValue("phase", out var phase))
            RequireOneOf("--phase", phase, PhaseValues);

        if (verb == "apply" && !options.ContainsKey("phase"))
            throw new CliUsageException("'apply' exige --phase setup-complete, first-logon ou interactive.");

        if (verb is "install" or "uninstall" && source is "all")
            throw new CliUsageException($"'{verb}' exige uma fonte específica: winget, msstore, choco, winps ou pwsh.");
    }

    private static void ValidateLogsAction(string action, Dictionary<string, string?> options)
    {
        if (action == "export" && (options.ContainsKey("source") || options.ContainsKey("level") || options.ContainsKey("lines")))
            throw new CliUsageException("'logs export' não aceita --source, --level nem --lines.");
    }

    private static void ValidateArity(string verb, List<string> rest, Dictionary<string, string?> options)
    {
        switch (verb)
        {
            case "search":
                Exactly(verb, rest, 1, "<consulta>");
                break;
            case "show":
                Exactly(verb, rest, 1, "<id>");
                break;
            case "install":
            case "uninstall":
                Exactly(verb, rest, 1, "<id>");
                break;
            case "export":
                Exactly(verb, rest, 1, "<caminho>");
                break;
            case "import":
                Exactly(verb, rest, 1, "<caminho>");
                break;
            case "apply":
                Exactly(verb, rest, 1, "<perfil.json>");
                break;
            case "error":
                Exactly(verb, rest, 1, "<código>");
                break;
            case "upgrade":
                if (rest.Count > 1)
                    throw new CliUsageException("'upgrade' aceita no máximo um <id>.");

                if (options.ContainsKey("all") && rest.Count == 1)
                    throw new CliUsageException("use <id> ou --all, não os dois.");

                if (!options.ContainsKey("all") && rest.Count == 0)
                    throw new CliUsageException("'upgrade' exige <id> ou --all.");

                if (rest.Count == 1 && options.TryGetValue("source", out var source) && source == "all")
                    throw new CliUsageException("'upgrade <id>' exige uma fonte específica: winget, msstore ou choco.");
                break;
            case "config":
            case "logs":
                // Aridade já validada por ação em Parse().
                break;
            case "bootstrap":
                if (rest.Count > 1)
                    throw new CliUsageException("'bootstrap' aceita no máximo um alvo.");

                if (rest.Count == 1 && Array.IndexOf(BootstrapTargets, rest[0]) < 0)
                    throw new CliUsageException($"alvo de bootstrap desconhecido: '{rest[0]}'. Use all, winget, msstore, choco ou tools.");
                break;
            default:
                if (rest.Count > 0)
                    throw new CliUsageException($"argumentos inesperados para '{verb}': {string.Join(' ', rest)}.");
                break;
        }
    }

    private static void RejectOptionOutside(Dictionary<string, string?> options, string option, bool applies, string action)
    {
        if (options.ContainsKey(option) && !applies)
            throw new CliUsageException($"--{option} não se aplica a 'lan {action}'.");
    }

    private static void Exactly(string verb, List<string> rest, int count, string placeholder)
    {
        if (rest.Count < count)
            throw new CliUsageException($"'{verb}' exige o argumento {placeholder}.");

        if (rest.Count > count)
            throw new CliUsageException($"argumentos inesperados para '{verb}': {string.Join(' ', rest.Skip(count))}.");
    }

    private static void RequireOneOf(string option, string? value, IEnumerable<string> allowed)
    {
        if (value is null || !allowed.Contains(value, StringComparer.Ordinal))
            throw new CliUsageException($"valor inválido para {option}: '{value}'. Valores aceitos: {string.Join(", ", allowed)}.");
    }
}
