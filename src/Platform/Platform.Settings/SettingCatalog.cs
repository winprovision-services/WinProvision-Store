using System.Globalization;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;

namespace WinProvision.Platform.Settings;

/// <summary>
/// Chaves pesquisáveis de <see cref="AppSettings"/> para <c>config get/set</c>. Cada chave tem leitura e escrita tipadas
/// e validação de faixa/valores. Sem reflexão: as chaves são uma tabela fixa.
/// </summary>
public static class SettingCatalog
{
    private static readonly string[] Sources = ["winget", "msstore", "choco", "winps", "pwsh"];
    private static readonly string[] Scopes = ["default", "user", "machine"];
    private static readonly string[] MinimumAges = ["none", "1", "3", "7", "14", "30", "custom"];
    private static readonly string[] NotificationLevels = ["all", "errors"];
    private static readonly string[] Themes = ["auto", "light", "dark"];
    private static readonly string[] StartupPages = ["default", "discover", "updates", "installed", "bundles", "settings"];
    private static readonly string[] NavMenuModes = ["auto", "docked", "overlay"];

    private static readonly SettingDefinition[] Definitions =
    [
        Choice("packages.defaultSource", "Fonte padrão de install/upgrade: winget, msstore, choco, winps ou pwsh.",
            s => s.Packages.DefaultSource, Sources,
            (s, v) => s with { Packages = s.Packages with { DefaultSource = v } }),
        Choice("packages.defaultScope", "Escopo padrão: default, user ou machine.",
            s => s.Packages.DefaultScope, Scopes,
            (s, v) => s with { Packages = s.Packages with { DefaultScope = v } }),
        Define("packages.ignored", "Pacotes ignorados em atualizações automáticas (lista separada por vírgulas).",
            s => s.Packages.IgnoredPackages, ParsePackageList,
            (s, v) => s with { Packages = s.Packages with { IgnoredPackages = v } }, FormatList),
        Choice("packages.minimumUpdateAge", "Idade mínima das atualizações: none, 1, 3, 7, 14, 30 (dias) ou custom.",
            s => s.Packages.MinimumUpdateAge, MinimumAges,
            (s, v) => s with { Packages = s.Packages with { MinimumUpdateAge = v } }),
        Define("packages.minimumUpdateAgeCustomDays", "Dias da idade mínima personalizada (0 a 365).",
            s => s.Packages.MinimumUpdateAgeCustomDays, v => ParseInt("packages.minimumUpdateAgeCustomDays", v, 0, 365),
            (s, v) => s with { Packages = s.Packages with { MinimumUpdateAgeCustomDays = v } }, FormatInt),
        Define("packages.disableInstallerHostWarning", "Desliga o aviso de mudança do host do instalador (WinGet): true ou false.",
            s => s.Packages.DisableInstallerHostChangeWarning, ParseBool,
            (s, v) => s with { Packages = s.Packages with { DisableInstallerHostChangeWarning = v } }, FormatBool),
        Define("autoUpdate.enabled", "Atualizações automáticas ativas: true ou false.",
            s => s.AutoUpdate.Enabled, ParseBool,
            (s, v) => s with { AutoUpdate = s.AutoUpdate with { Enabled = v } }, FormatBool),
        Define("autoUpdate.intervalHours", "Intervalo entre verificações automáticas, em horas (1 a 720).",
            s => s.AutoUpdate.IntervalHours, v => ParseInt("autoUpdate.intervalHours", v, 1, 720),
            (s, v) => s with { AutoUpdate = s.AutoUpdate with { IntervalHours = v } }, FormatInt),
        Define("notifications.enabled", "Notificações nativas ativas: true ou false.",
            s => s.Notifications.Enabled, ParseBool,
            (s, v) => s with { Notifications = s.Notifications with { Enabled = v } }, FormatBool),
        Choice("notifications.level", "Nível de notificação: all ou errors.",
            s => s.Notifications.Level, NotificationLevels,
            (s, v) => s with { Notifications = s.Notifications with { Level = v } }),
        Define("notifications.updates", "Notificar atualizações: true ou false.",
            s => s.Notifications.Updates, ParseBool,
            (s, v) => s with { Notifications = s.Notifications with { Updates = v } }, FormatBool),
        Define("notifications.errors", "Notificar operações com falha: true ou false.",
            s => s.Notifications.Errors, ParseBool,
            (s, v) => s with { Notifications = s.Notifications with { Errors = v } }, FormatBool),
        Define("notifications.success", "Notificar operações concluídas: true ou false.",
            s => s.Notifications.Success, ParseBool,
            (s, v) => s with { Notifications = s.Notifications with { Success = v } }, FormatBool),
        Define("notifications.progress", "Aviso silencioso de operações em andamento: true ou false.",
            s => s.Notifications.Progress, ParseBool,
            (s, v) => s with { Notifications = s.Notifications with { Progress = v } }, FormatBool),
        Define("logs.maxMegabytes", "Tamanho máximo de cada log ativo, em MB (1 a 100).",
            s => s.Logs.MaxMegabytes, v => ParseInt("logs.maxMegabytes", v, 1, 100),
            (s, v) => s with { Logs = s.Logs with { MaxMegabytes = v } }, FormatInt),
        Define("logs.backupCount", "Quantidade de logs rotacionados mantidos (0 a 10).",
            s => s.Logs.BackupCount, v => ParseInt("logs.backupCount", v, 0, 10),
            (s, v) => s with { Logs = s.Logs with { BackupCount = v } }, FormatInt),
        Define("logs.redactUsername", "Oculta o nome do usuário nos registros: true ou false.",
            s => s.Logs.RedactUsername, ParseBool,
            (s, v) => s with { Logs = s.Logs with { RedactUsername = v } }, FormatBool),
        Define("lan.enabled", "Cache LAN antes da internet nos downloads (SHA-256 obrigatório): true ou false.",
            s => s.Lan.Enabled, ParseBool,
            (s, v) => s with { Lan = s.Lan with { Enabled = v } }, FormatBool),
        Define("elevation.prohibited", "Proíbe qualquer elevação pelo WinProvision Elevator: true ou false.",
            s => s.Elevation.Prohibited, ParseBool,
            (s, v) => s with { Elevation = s.Elevation with { Prohibited = v } }, FormatBool),
        Define("elevation.cacheOnce", "Pede o UAC uma vez e reutiliza até fechar o aplicativo: true ou false.",
            s => s.Elevation.CacheOnce, ParseBool,
            (s, v) => s with { Elevation = s.Elevation with { CacheOnce = v } }, FormatBool),
        Define("elevation.cachePerBatch", "Pede o UAC uma vez por lote de operações: true ou false.",
            s => s.Elevation.CachePerBatch, ParseBool,
            (s, v) => s with { Elevation = s.Elevation with { CachePerBatch = v } }, FormatBool),
        Define("update.selfEnabled", "Atualização automática do próprio WinProvision: true ou false.",
            s => s.AutoUpdate.SelfUpdateEnabled, ParseBool,
            (s, v) => s with { AutoUpdate = s.AutoUpdate with { SelfUpdateEnabled = v } }, FormatBool),
        Define("update.prerelease", "Instala versões de pré-lançamento do WinProvision: true ou false.",
            s => s.AutoUpdate.IncludePrerelease, ParseBool,
            (s, v) => s with { AutoUpdate = s.AutoUpdate with { IncludePrerelease = v } }, FormatBool),
        Define("update.showNotes", "Mostra as notas de versão depois de atualizar: true ou false.",
            s => s.AutoUpdate.ShowReleaseNotes, ParseBool,
            (s, v) => s with { AutoUpdate = s.AutoUpdate with { ShowReleaseNotes = v } }, FormatBool),
        Define("update.installWhenIdle", "Instala as atualizações do aplicativo quando ele está ocioso: true ou false.",
            s => s.AutoUpdate.InstallWhenIdle, ParseBool,
            (s, v) => s with { AutoUpdate = s.AutoUpdate with { InstallWhenIdle = v } }, FormatBool),
        Define("update.releaseApiUrl", "URL HTTPS de releases/latest do GitHub para self-update. Vazio usa o repositório oficial.",
            s => s.AutoUpdate.ReleaseApiUrl, ParseReleaseApiUrl,
            (s, v) => s with { AutoUpdate = s.AutoUpdate with { ReleaseApiUrl = v } }, v => v ?? string.Empty),
        Define("backup.cloudEnabled", "Backup automático da lista de pacotes no Gist: true ou false.",
            s => s.CloudBackup.CloudEnabled, ParseBool,
            (s, v) => s with { CloudBackup = s.CloudBackup with { CloudEnabled = v } }, FormatBool),
        Define("backup.localEnabled", "Backup local automático da lista de pacotes: true ou false.",
            s => s.CloudBackup.LocalEnabled, ParseBool,
            (s, v) => s with { CloudBackup = s.CloudBackup with { LocalEnabled = v } }, FormatBool),
        Define("backup.directory", "Pasta do backup local. Vazio usa a pasta padrão.",
            s => s.CloudBackup.LocalDirectory, ParseBackupDirectory,
            (s, v) => s with { CloudBackup = s.CloudBackup with { LocalDirectory = v } }, v => v ?? string.Empty),
        Define("backup.fileName", "Nome do arquivo de backup, sem extensão. Vazio usa o nome padrão.",
            s => s.CloudBackup.LocalFileName, ParseBackupFileName,
            (s, v) => s with { CloudBackup = s.CloudBackup with { LocalFileName = v } }, v => v ?? string.Empty),
        Define("backup.timestamping", "Um arquivo por backup, com data no nome: true ou false.",
            s => s.CloudBackup.Timestamping, ParseBool,
            (s, v) => s with { CloudBackup = s.CloudBackup with { Timestamping = v } }, FormatBool),
        Choice("interface.theme", "Tema do aplicativo: auto, light ou dark.",
            s => s.Interface.Theme, Themes,
            (s, v) => s with { Interface = s.Interface with { Theme = v } }),
        Define("interface.useSystemFont", "Usa a fonte de interface do Windows: true ou false.",
            s => s.Interface.UseSystemFont, ParseBool,
            (s, v) => s with { Interface = s.Interface with { UseSystemFont = v } }, FormatBool),
        Choice("interface.navMenuMode", "Menu de navegação: auto, docked ou overlay.",
            s => s.Interface.NavMenuMode, NavMenuModes,
            (s, v) => s with { Interface = s.Interface with { NavMenuMode = v } }),
        Choice("interface.startupPage", "Página inicial: default, discover, updates, installed, bundles ou settings.",
            s => s.Interface.StartupPage, StartupPages,
            (s, v) => s with { Interface = s.Interface with { StartupPage = v } }),
        Define("interface.autoSoftwareRendering", "Renderização por software quando não há GPU (vale no próximo início): true ou false.",
            s => s.Interface.AutoSoftwareRendering, ParseBool,
            (s, v) => s with { Interface = s.Interface with { AutoSoftwareRendering = v } }, FormatBool),
        Define("interface.keepRunningInBackground", "Mantém o aplicativo em execução na bandeja ao fechar a janela: true ou false.",
            s => s.Interface.KeepRunningInBackground, ParseBool,
            (s, v) => s with { Interface = s.Interface with { KeepRunningInBackground = v } }, FormatBool),
        Define("interface.showTrayIcon", "Mostra o ícone na bandeja do sistema (exige o modo segundo plano): true ou false.",
            s => s.Interface.ShowTrayIcon, ParseBool,
            (s, v) => s with { Interface = s.Interface with { ShowTrayIcon = v } }, FormatBool),
        Define("interface.showIcons", "Mostra os ícones dos pacotes: true ou false.",
            s => s.Interface.ShowIcons, ParseBool,
            (s, v) => s with { Interface = s.Interface with { ShowIcons = v } }, FormatBool),
        Define("interface.showIllustrations", "Mostra as ilustrações dos pacotes: true ou false.",
            s => s.Interface.ShowIllustrations, ParseBool,
            (s, v) => s with { Interface = s.Interface with { ShowIllustrations = v } }, FormatBool),
        Define("interface.selectUpdatesByDefault", "Marca por padrão os pacotes atualizáveis: true ou false.",
            s => s.Interface.SelectUpdatesByDefault, ParseBool,
            (s, v) => s with { Interface = s.Interface with { SelectUpdatesByDefault = v } }, FormatBool),
        Define("interface.showVersionInTitleBar", "Mostra o número da versão na barra de título: true ou false.",
            s => s.Interface.ShowVersionInTitleBar, ParseBool,
            (s, v) => s with { Interface = s.Interface with { ShowVersionInTitleBar = v } }, FormatBool),
        Define("interface.disableListingTimeout", "Remove o limite de 1 minuto por provedor nas listagens de pacotes: true ou false.",
            s => s.Interface.DisableListingTimeout, ParseBool,
            (s, v) => s with { Interface = s.Interface with { DisableListingTimeout = v } }, FormatBool),
        Define("interface.optimizeBackgroundCpu", "Liga o modo de eficiência (EcoQoS) com a janela minimizada e ociosa: true ou false.",
            s => s.Interface.OptimizeBackgroundCpu, ParseBool,
            (s, v) => s with { Interface = s.Interface with { OptimizeBackgroundCpu = v } }, FormatBool),
        Define("interface.installInstalledInBundles", "Ao instalar uma coleção, reinstala também os pacotes já instalados: true ou false.",
            s => s.Interface.InstallInstalledInBundles, ParseBool,
            (s, v) => s with { Interface = s.Interface with { InstallInstalledInBundles = v } }, FormatBool),
        Define("interface.iconDatabaseUrl", "URL HTTPS de uma base própria de ícones e capturas de tela. Vazio não usa base remota.",
            s => s.Interface.IconDatabaseUrl, ParseReleaseApiUrl,
            (s, v) => s with { Interface = s.Interface with { IconDatabaseUrl = v } }, v => v ?? string.Empty),
        Define("interface.checkIntegrityAtStartup", "Confere as ferramentas de Tools/ ao abrir o aplicativo: true ou false.",
            s => s.Interface.CheckIntegrityAtStartup, ParseBool,
            (s, v) => s with { Interface = s.Interface with { CheckIntegrityAtStartup = v } }, FormatBool),
        Define("interface.waitForInternet", "Espera ter Internet (até 30 s) antes de listar pacotes: true ou false.",
            s => s.Interface.WaitForInternet, ParseBool,
            (s, v) => s with { Interface = s.Interface with { WaitForInternet = v } }, FormatBool),
        Define("proxy.enabled", "Conecta à Internet por um proxy personalizado: true ou false.",
            s => s.Proxy.Enabled, ParseBool,
            (s, v) => s with { Proxy = s.Proxy with { Enabled = v } }, FormatBool),
        Define("proxy.url", "Endereço do proxy (http, https, socks4 ou socks5), sem usuário e senha. Vazio limpa.",
            s => s.Proxy.Url, ParseProxyUrl,
            (s, v) => s with { Proxy = s.Proxy with { Url = v } }, v => v ?? string.Empty),
        Define("proxy.authEnabled", "Autentica no proxy com usuário e senha (a senha fica no cofre DPAPI): true ou false.",
            s => s.Proxy.AuthEnabled, ParseBool,
            (s, v) => s with { Proxy = s.Proxy with { AuthEnabled = v } }, FormatBool),
        Define("proxy.username", "Usuário do proxy. Vazio limpa.",
            s => s.Proxy.Username, ParseProxyUsername,
            (s, v) => s with { Proxy = s.Proxy with { Username = v } }, v => v ?? string.Empty),
        Define("backup.maxCount", "Backups com data mantidos (0 mantém todos, até 1000).",
            s => s.CloudBackup.MaxLocalBackups, v => ParseInt("backup.maxCount", v, 0, 1000),
            (s, v) => s with { CloudBackup = s.CloudBackup with { MaxLocalBackups = v } }, FormatInt),
    ];

    public static IReadOnlyList<SettingDefinition> All => Definitions;

    public static bool TryFind(string key, out SettingDefinition definition)
    {
        foreach (var candidate in Definitions)
        {
            if (string.Equals(candidate.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                definition = candidate;
                return true;
            }
        }

        definition = null!;
        return false;
    }

    /// <summary>Texto atual de uma chave.</summary>
    public static string Read(AppSettings settings, SettingDefinition definition) => definition.Read(settings);

    /// <summary>Aplica <paramref name="value"/> à chave, validando-o. Não altera nada quando há erro.</summary>
    public static OperationResult<AppSettings> Apply(AppSettings settings, SettingDefinition definition, string value) =>
        definition.Write(settings, value);

    /// <summary>Confirma que todas as chaves aceitam o valor atual. Usado antes de gravar ou importar.</summary>
    public static OperationResult Validate(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.SchemaVersion != AppSettings.CurrentSchemaVersion)
            return OperationResult.Fail(OperationErrorCode.InvalidArgument,
                $"versão de configuração não suportada: {settings.SchemaVersion}.");

        foreach (var definition in Definitions)
        {
            var applied = definition.Write(settings, definition.Read(settings));
            if (!applied.IsSuccess)
                return OperationResult.Fail(OperationErrorCode.InvalidArgument, $"{definition.Key}: {applied.Message}");
        }

        return OperationResult.Ok();
    }

    private static SettingDefinition Choice(string key, string description, Func<AppSettings, string> read, string[] allowed,
        Func<AppSettings, string, AppSettings> update) =>
        Define(key, description, read, v => ParseChoice(key, v, allowed), update, v => v);

    private static SettingDefinition Define<T>(string key, string description, Func<AppSettings, T> read,
        Func<string, OperationResult<T>> parse, Func<AppSettings, T, AppSettings> update, Func<T, string> format) =>
        new(key, description,
            settings => format(read(settings)),
            (settings, raw) =>
            {
                var parsed = parse(raw);
                return parsed.IsSuccess
                    ? OperationResults.Ok(update(settings, parsed.Value!))
                    : OperationResults.Fail<AppSettings>(OperationErrorCode.InvalidArgument, parsed.Message ?? "valor inválido.");
            });

    private static OperationResult<bool> ParseBool(string raw) => raw.Trim().ToLowerInvariant() switch
    {
        "true" or "1" or "yes" or "on" or "sim" => OperationResults.Ok(true),
        "false" or "0" or "no" or "off" or "não" or "nao" => OperationResults.Ok(false),
        _ => OperationResults.Fail<bool>(OperationErrorCode.InvalidArgument, $"'{raw}' não é true ou false."),
    };

    private static OperationResult<int> ParseInt(string key, string raw, int min, int max)
    {
        if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value < min || value > max)
            return OperationResults.Fail<int>(OperationErrorCode.InvalidArgument, $"use um inteiro entre {min} e {max}.");

        return OperationResults.Ok(value);
    }

    private static OperationResult<string> ParseChoice(string key, string raw, string[] allowed)
    {
        foreach (var option in allowed)
        {
            if (string.Equals(option, raw.Trim(), StringComparison.OrdinalIgnoreCase))
                return OperationResults.Ok(option);
        }

        return OperationResults.Fail<string>(OperationErrorCode.InvalidArgument,
            $"use uma das opções: {string.Join(", ", allowed)}.");
    }

    private static OperationResult<string[]> ParsePackageList(string raw)
    {
        var items = new List<string>();
        foreach (var part in raw.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Any(char.IsWhiteSpace))
                return OperationResults.Fail<string[]>(OperationErrorCode.InvalidArgument,
                    $"identificador de pacote inválido: '{part}'.");

            if (!items.Contains(part, StringComparer.OrdinalIgnoreCase))
                items.Add(part);
        }

        return OperationResults.Ok(items.ToArray());
    }

    private static OperationResult<string?> ParseReleaseApiUrl(string raw)
    {
        var value = raw.Trim();
        if (value.Length == 0)
            return OperationResults.Ok<string?>(null);

        return Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            ? OperationResults.Ok<string?>(value)
            : OperationResults.Fail<string?>(OperationErrorCode.InvalidArgument, "use uma URL HTTPS absoluta.");
    }

    private static OperationResult<string?> ParseProxyUrl(string raw)
    {
        var value = raw.Trim();
        if (value.Length == 0)
            return OperationResults.Ok<string?>(null);

        return WinProvision.Core.Network.ProxyRuntime.IsValidProxyUrl(value, out _)
            ? OperationResults.Ok<string?>(value)
            : OperationResults.Fail<string?>(OperationErrorCode.InvalidArgument, "use http, https, socks4 ou socks5 com o endereço, sem usuário e senha.");
    }

    private static OperationResult<string?> ParseProxyUsername(string raw)
    {
        var value = raw.Trim();
        return value.Length <= 256
            ? OperationResults.Ok<string?>(value.Length == 0 ? null : value)
            : OperationResults.Fail<string?>(OperationErrorCode.InvalidArgument, "use até 256 caracteres.");
    }

    private static OperationResult<string?> ParseBackupDirectory(string raw)
    {
        var value = raw.Trim();
        if (value.Length == 0)
            return OperationResults.Ok<string?>(null);

        return Path.IsPathFullyQualified(value)
            ? OperationResults.Ok<string?>(value)
            : OperationResults.Fail<string?>(OperationErrorCode.InvalidArgument, "use um caminho completo de pasta.");
    }

    private static OperationResult<string?> ParseBackupFileName(string raw)
    {
        var value = raw.Trim();
        if (value.Length == 0)
            return OperationResults.Ok<string?>(null);

        return value.Length <= 100 && value.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            ? OperationResults.Ok<string?>(value)
            : OperationResults.Fail<string?>(OperationErrorCode.InvalidArgument, "use um nome de arquivo válido, com até 100 caracteres.");
    }

    private static string FormatBool(bool value) => value ? "true" : "false";

    private static string FormatInt(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string FormatList(string[] values) => string.Join(", ", values);
}

/// <summary>Uma chave de configuração: nome, descrição, leitura como texto e escrita validada.</summary>
public sealed record SettingDefinition(
    string Key,
    string Description,
    Func<AppSettings, string> Read,
    Func<AppSettings, string, OperationResult<AppSettings>> Write);
