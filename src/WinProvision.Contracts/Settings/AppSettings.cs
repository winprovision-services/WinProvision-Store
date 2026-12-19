namespace WinProvision.Contracts.Settings;

/// <summary>
/// Preferências gerais do WinProvision persistidas em <c>settings.json</c>. Nunca contém segredos: tokens ficam em
/// <see cref="ISecureSettingsStore"/> (DPAPI). Alterações passam por <c>with</c> e por validação em
/// <c>SettingCatalog</c>. As propriedades usam <c>set</c> (não <c>init</c>) porque o gerador source-generated do
/// System.Text.Json não aplica inicializadores de propriedades <c>init</c> ao desserializar: os padrões se perderiam.
/// </summary>
public sealed record AppSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public PackageSettings Packages { get; set; } = new();

    public AutoUpdateSettings AutoUpdate { get; set; } = new();

    public NotificationSettings Notifications { get; set; } = new();

    public LogSettings Logs { get; set; } = new();

    public CloudBackupSettings CloudBackup { get; set; } = new();

    public LanSettings Lan { get; set; } = new();

    public ElevationSettings Elevation { get; set; } = new();

    public InstallOptionsSettings InstallOptions { get; set; } = new();

    public ExtensionSettings Extensions { get; set; } = new();

    public NavigationSettings Navigation { get; set; } = new();

    public OfficeSettings Office { get; set; } = new();

    public InterfaceSettings Interface { get; set; } = new();

    /// <summary>Idioma de exibição da interface (pasta em src/Languages). Não confundir com <see cref="OfficeSettings.Language"/>.</summary>
    public string DisplayLanguage { get; set; } = "pt-br";

    public ProxySettings Proxy { get; set; } = new();

    public ManagerSettings Managers { get; set; } = new();

    /// <summary>
    /// Mantém no painel as operações bem-sucedidas. Desligado, elas somem após 5 segundos (padrão do UniGetUI).
    /// </summary>
    public bool KeepSuccessfulOperations { get; set; }

    /// <summary>Quantas instalações, atualizações e remoções rodam ao mesmo tempo (1 a 20).</summary>
    public int ParallelOperations { get; set; } = 1;

    /// <summary>Pergunta se devem ser excluídos os atalhos que uma instalação criou na área de trabalho.</summary>
    public bool AskDeleteDesktopShortcuts { get; set; }

    public bool AskDeleteStartMenuShortcuts { get; set; }

    /// <summary>Exclui sem perguntar os atalhos novos da área de trabalho criados por uma instalação (só vale com <see cref="AskDeleteDesktopShortcuts"/>).</summary>
    public bool RemoveAllDesktopShortcuts { get; set; }

    /// <summary>Pasta padrão de "Baixar instalador"; vazio mantém a escolha a cada download.</summary>
    public string InstallerDownloadDirectory { get; set; } = string.Empty;

    /// <summary>Esquema de nome do instalador baixado: <c>publisher</c>, <c>name_version</c>, <c>id_version</c> ou <c>publisher_version</c>.</summary>
    public string InstallerFileNameScheme { get; set; } = "publisher";
}

/// <summary>
/// Executáveis dos gerenciadores de pacotes. Restrito como as opções de instalação: desligado por padrão, não aparece
/// em <c>config set</c> e a importação de configurações nunca o liga sozinha.
/// </summary>
public sealed record ManagerSettings
{
    /// <summary>Permite usar, no lugar do executável encontrado, o caminho escolhido em <see cref="Paths"/>.</summary>
    public bool AllowCustomPaths { get; set; }

    /// <summary>Caminho escolhido por gerenciador (<c>winget</c>, <c>choco</c>, <c>pwsh</c>…). Só vale com <see cref="AllowCustomPaths"/>.</summary>
    public Dictionary<string, string> Paths
    {
        get => _paths;
        // O desserializador cria o dicionário com comparação padrão; copiar garante que "WinGet" e "winget" sejam o mesmo.
        set => _paths = new Dictionary<string, string>(value ?? [], StringComparer.OrdinalIgnoreCase);
    }

    private Dictionary<string, string> _paths = new(StringComparer.OrdinalIgnoreCase);

    // Dicionários em records usam igualdade por referência; a comparação aqui é por conteúdo.
    public bool Equals(ManagerSettings? other) =>
        other is not null
        && AllowCustomPaths == other.AllowCustomPaths
        && Paths.Count == other.Paths.Count
        && Paths.All(p => other.Paths.TryGetValue(p.Key, out var v) && string.Equals(p.Value, v, StringComparison.OrdinalIgnoreCase));

    public override int GetHashCode() => HashCode.Combine(AllowCustomPaths, Paths.Count);
}

/// <summary>Aparência e navegação (BLOCO-109): tema, fonte do Windows e modo do menu lateral.</summary>
public sealed record InterfaceSettings
{
    /// <summary><c>auto</c> segue o Windows; <c>light</c> ou <c>dark</c> fixam o tema.</summary>
    public string Theme { get; set; } = "auto";

    /// <summary>Usa a fonte de interface configurada no Windows no lugar da padrão do aplicativo.</summary>
    public bool UseSystemFont { get; set; }

    /// <summary><c>auto</c> ancora o menu em janelas largas; <c>docked</c> sempre ancorado; <c>overlay</c> sempre deslizante.</summary>
    public string NavMenuMode { get; set; } = "auto";

    /// <summary>Página aberta ao iniciar (BLOCO-111): <c>default</c>, <c>discover</c>, <c>updates</c>, <c>installed</c>, <c>bundles</c> ou <c>settings</c>.</summary>
    public string StartupPage { get; set; } = "default";

    /// <summary>Mantém o aplicativo em execução, na bandeja, quando a janela é fechada (BLOCO-113).</summary>
    public bool KeepRunningInBackground { get; set; }

    /// <summary>Mostra o ícone na bandeja; só tem efeito com <see cref="KeepRunningInBackground"/>.</summary>
    public bool ShowTrayIcon { get; set; } = true;

    /// <summary>Usa renderização por software quando o Windows não tem GPU de hardware (BLOCO-112). Vale no próximo início.</summary>
    public bool AutoSoftwareRendering { get; set; } = true;

    /// <summary>Mostra os ícones dos pacotes (BLOCO-110).</summary>
    public bool ShowIcons { get; set; } = true;

    /// <summary>Mostra as ilustrações (capturas de tela) dos pacotes.</summary>
    public bool ShowIllustrations { get; set; } = true;

    /// <summary>Deixa marcados, por padrão, os pacotes que a página Atualizações encontra.</summary>
    public bool SelectUpdatesByDefault { get; set; } = true;

    /// <summary>Mostra o número da versão ao lado do nome na barra de título (BLOCO-128, experimental).</summary>
    public bool ShowVersionInTitleBar { get; set; }

    /// <summary>Tira o limite de 1 minuto por provedor nas listagens de pacotes (BLOCO-129, experimental).</summary>
    public bool DisableListingTimeout { get; set; }

    /// <summary>Liga o modo de eficiência (EcoQoS) com a janela minimizada e nada em andamento (BLOCO-130, experimental).</summary>
    public bool OptimizeBackgroundCpu { get; set; } = true;

    /// <summary>A instalação em lote de uma coleção também reinstala os pacotes já instalados (BLOCO-131, experimental).</summary>
    public bool InstallInstalledInBundles { get; set; }

    /// <summary>URL HTTPS de uma base própria de ícones e capturas de tela; nulo não usa base remota (BLOCO-132, experimental).</summary>
    public string? IconDatabaseUrl { get; set; }

    /// <summary>Confere as ferramentas de Tools/ ao abrir o aplicativo (BLOCO-133, experimental). Padrão ligado, como no UniGetUI.</summary>
    public bool CheckIntegrityAtStartup { get; set; } = true;

    /// <summary>Espera o computador ter Internet (até 30 s) antes de listar pacotes (BLOCO-134, experimental). Padrão ligado.</summary>
    public bool WaitForInternet { get; set; } = true;
}

/// <summary>
/// Proxy de rede (BLOCO-135). A senha não fica aqui: vai para o <see cref="ISecureSettingsStore"/> (DPAPI) com o nome
/// <c>proxy.password</c>. O endereço não pode trazer usuário e senha embutidos.
/// </summary>
public sealed record ProxySettings
{
    public bool Enabled { get; set; }

    /// <summary>Endereço do proxy (<c>http</c>, <c>https</c>, <c>socks4</c> ou <c>socks5</c>), sem credenciais.</summary>
    public string? Url { get; set; }

    public bool AuthEnabled { get; set; }

    public string? Username { get; set; }
}

/// <summary>Extensões opcionais. Todas desligadas por padrão, como no UniGetUI; ligada, aparece no menu "Mais".</summary>
public sealed record ExtensionSettings
{
    public bool WindowsUpdate { get; set; }

    public bool Drivers { get; set; }

    public bool AgentSkills { get; set; }

    public bool GitRepositories { get; set; }

    public bool Provisioning { get; set; }

    public bool Lan { get; set; }

    public bool Office { get; set; }

    /// <summary>Extensões fixadas pelos blocos 65/66. Só é lida enquanto <see cref="NavigationSettings.More"/> for nulo.</summary>
    public string Pinned { get; set; } = "";
}

/// <summary>Configurações gerais da extensão Office, usadas por qualquer produto instalado ou baixado.</summary>
public sealed record OfficeSettings
{
    /// <summary>Produto (suíte) instalado quando se escolhem os aplicativos. Padrão: a edição Home.</summary>
    public string Product { get; set; } = "HomeBusiness2024Retail";

    public string Architecture { get; set; } = "64";

    /// <summary>Canal de atualização; vazio usa o canal próprio de cada produto.</summary>
    public string Channel { get; set; } = "";

    public string Language { get; set; } = "pt-br";

    public bool RemoveMsi { get; set; }

    public bool UpdatesEnabled { get; set; } = true;

    /// <summary>Endereço HTTPS do Office Deployment Tool; vazio usa <c>WINPROVISION_ODT_URL</c>.</summary>
    public string ToolUrl { get; set; } = "";

    public string ToolSha256 { get; set; } = "";
}

/// <summary>Disposição da barra lateral e da página "Mais" (chaves separadas por vírgula).</summary>
public sealed record NavigationSettings
{
    /// <summary>Ordem das páginas móveis; vazio segue a ordem padrão.</summary>
    public string Order { get; set; } = "";

    /// <summary>Páginas enviadas a "Mais"; nulo usa o padrão, vazio significa nenhuma.</summary>
    public string? More { get; set; }
}

/// <summary>O que das opções de instalação pode chegar à linha de comando. Desligado por padrão, como no UniGetUI.</summary>
public sealed record InstallOptionsSettings
{
    public bool AllowCustomArguments { get; set; }

    public bool AllowPrePostCommands { get; set; }

    /// <summary>Mantém, ao abrir uma coleção, os argumentos personalizados do arquivo. Só vale com <see cref="AllowCustomArguments"/>.</summary>
    public bool AllowImportingArguments { get; set; }

    /// <summary>Mantém, ao abrir uma coleção, os comandos pré e pós-operação do arquivo. Só vale com <see cref="AllowPrePostCommands"/>.</summary>
    public bool AllowImportingCommands { get; set; }

    /// <summary>Encerra à força os processos que não fecham quando pedido.</summary>
    public bool ForceKillProcesses { get; set; }

    /// <summary>Usa <c>%VARIAVEL%</c> em vez de <c>&lt;VARIAVEL&gt;</c> nos argumentos e locais personalizados.</summary>
    public bool ExpandEnvVarsWithPercentSyntax { get; set; }
}

/// <summary>Cache de instaladores na LAN antes da internet (BLOCO-27). Desligado por padrão.</summary>
public sealed record LanSettings
{
    /// <summary>Quando <c>true</c>, downloads consultam peers LAN com o SHA-256 esperado antes de baixar da internet.</summary>
    public bool Enabled { get; set; }

    /// <summary>Nome anunciado aos outros dispositivos; vazio usa o nome do computador.</summary>
    public string Alias { get; set; } = "";

    /// <summary>Porta do servidor LAN.</summary>
    public int Port { get; set; } = 53317;

    /// <summary>Pasta compartilhada, onde caem os arquivos recebidos; vazio usa a pasta padrão.</summary>
    public string ShareDirectory { get; set; } = "";

    /// <summary>Liga o servidor ao abrir o aplicativo.</summary>
    public bool AutoStart { get; set; }

    /// <summary>Exige PIN de quem envia ou baixa. O PIN fica no <see cref="ISecureSettingsStore"/>.</summary>
    public bool RequirePin { get; set; }

    /// <summary>Recebe sem perguntar (processo autônomo). Desligado: cada envio espera o aceite na tela.</summary>
    public bool AcceptWithoutAsking { get; set; }

    /// <summary>Alias dos dispositivos favoritos.</summary>
    public string[] Favorites { get; set; } = [];

    /// <summary>Endereços (<c>ip:porta</c>) adicionados à mão.</summary>
    public string[] ManualPeers { get; set; } = [];

    // Arrays em records usam igualdade por referência; a comparação aqui é por conteúdo.
    public bool Equals(LanSettings? other) =>
        other is not null
        && Enabled == other.Enabled
        && Alias == other.Alias
        && Port == other.Port
        && ShareDirectory == other.ShareDirectory
        && AutoStart == other.AutoStart
        && RequirePin == other.RequirePin
        && AcceptWithoutAsking == other.AcceptWithoutAsking
        && Favorites.AsSpan().SequenceEqual(other.Favorites)
        && ManualPeers.AsSpan().SequenceEqual(other.ManualPeers);

    public override int GetHashCode() => HashCode.Combine(Enabled, Alias, Port, ShareDirectory, AutoStart, RequirePin, Favorites.Length, ManualPeers.Length);
}

/// <summary>Preferências de pacotes usadas por <c>install</c>/<c>upgrade</c> quando a CLI não recebe opções explícitas.</summary>
public sealed record PackageSettings
{
    /// <summary>Fonte padrão: <c>winget</c>, <c>msstore</c> ou <c>choco</c>.</summary>
    public string DefaultSource { get; set; } = "winget";

    /// <summary>Escopo padrão: <c>default</c>, <c>user</c> ou <c>machine</c>.</summary>
    public string DefaultScope { get; set; } = "default";

    /// <summary>Identificadores de pacote ignorados em atualizações automáticas.</summary>
    public string[] IgnoredPackages { get; set; } = [];

    /// <summary>Idade mínima de uma atualização: <c>none</c>, <c>1</c>, <c>3</c>, <c>7</c>, <c>14</c>, <c>30</c> (dias) ou <c>custom</c>.</summary>
    public string MinimumUpdateAge { get; set; } = "none";

    /// <summary>Dias usados quando <see cref="MinimumUpdateAge"/> é <c>custom</c> (0 a 365).</summary>
    public int MinimumUpdateAgeCustomDays { get; set; } = 7;

    /// <summary>Desliga o aviso de que o instalador de uma atualização do WinGet vem de outro host (chave invertida, como no UniGetUI).</summary>
    public bool DisableInstallerHostChangeWarning { get; set; }

    /// <summary>
    /// Idade mínima por gerenciador (<c>winget</c>, <c>pwsh</c>…): mesmos valores de <see cref="MinimumUpdateAge"/>. Sem entrada,
    /// vale a idade mínima global.
    /// </summary>
    public Dictionary<string, string> ManagerMinimumUpdateAge
    {
        get => _managerAge;
        set => _managerAge = new Dictionary<string, string>(value ?? [], StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Dias do gerenciador cuja idade mínima é <c>custom</c> (0 a 365), como texto.</summary>
    public Dictionary<string, string> ManagerMinimumUpdateAgeCustomDays
    {
        get => _managerAgeDays;
        set => _managerAgeDays = new Dictionary<string, string>(value ?? [], StringComparer.OrdinalIgnoreCase);
    }

    private Dictionary<string, string> _managerAge = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string> _managerAgeDays = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Idade mínima global em dias; 0 não filtra. Valor desconhecido também não filtra.</summary>
    public int ResolveMinimumUpdateAgeDays() => ResolveDays(MinimumUpdateAge, MinimumUpdateAgeCustomDays.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Idade mínima em dias para um gerenciador: a dele, se houver; senão a global.</summary>
    public int ResolveMinimumUpdateAgeDays(string providerId)
    {
        if (!string.IsNullOrEmpty(providerId) && _managerAge.TryGetValue(providerId, out var age) && !string.IsNullOrWhiteSpace(age))
            return ResolveDays(age, _managerAgeDays.GetValueOrDefault(providerId));

        return ResolveMinimumUpdateAgeDays();
    }

    private static int ResolveDays(string age, string? customDays) =>
        (age == "custom" ? customDays : age) is { } text
        && int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var days)
            ? Math.Clamp(days, 0, 365)
            : 0;

    // Arrays em records usam igualdade por referência; a comparação aqui é por conteúdo.
    public bool Equals(PackageSettings? other) =>
        other is not null
        && DefaultSource == other.DefaultSource
        && DefaultScope == other.DefaultScope
        && MinimumUpdateAge == other.MinimumUpdateAge
        && MinimumUpdateAgeCustomDays == other.MinimumUpdateAgeCustomDays
        && DisableInstallerHostChangeWarning == other.DisableInstallerHostChangeWarning
        && SameEntries(_managerAge, other._managerAge)
        && SameEntries(_managerAgeDays, other._managerAgeDays)
        && IgnoredPackages.AsSpan().SequenceEqual(other.IgnoredPackages);

    private static bool SameEntries(Dictionary<string, string> a, Dictionary<string, string> b) =>
        a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var v) && string.Equals(p.Value, v, StringComparison.OrdinalIgnoreCase));

    public override int GetHashCode() => HashCode.Combine(DefaultSource, DefaultScope, IgnoredPackages.Length, MinimumUpdateAge, MinimumUpdateAgeCustomDays, DisableInstallerHostChangeWarning, _managerAge.Count);
}

/// <summary>Atualizações automáticas de pacotes e do próprio aplicativo (BLOCO-24).</summary>
public sealed record AutoUpdateSettings
{
    public bool Enabled { get; set; }

    /// <summary>Autoatualização do próprio WinProvision, independente da atualização de pacotes.</summary>
    public bool SelfUpdateEnabled { get; set; }

    /// <summary>Instala a nova versão com a janela fora da tela e sem operações (exige executar como administrador).</summary>
    public bool InstallWhenIdle { get; set; }

    /// <summary>Mostra as notas de versão na primeira abertura depois de atualizar.</summary>
    public bool ShowReleaseNotes { get; set; } = true;

    /// <summary>Aceita versões de pré-lançamento do WinProvision.</summary>
    public bool IncludePrerelease { get; set; }

    /// <summary>Intervalo mínimo entre verificações, em horas (1 a 720).</summary>
    public int IntervalHours { get; set; } = 24;

    /// <summary>Não instala sozinho em conexão limitada.</summary>
    public bool SkipOnMetered { get; set; } = true;

    /// <summary>Não instala sozinho com o computador na bateria.</summary>
    public bool SkipOnBattery { get; set; } = true;

    /// <summary>Não instala sozinho com a economia de bateria ligada.</summary>
    public bool SkipOnBatterySaver { get; set; } = true;

    /// <summary>Fecha o aplicativo quando as atualizações automáticas terminam.</summary>
    public bool QuitAfterUpdates { get; set; }

    /// <summary>Fecha o aplicativo quando a verificação automática não encontra o que instalar.</summary>
    public bool QuitWhenNothingToInstall { get; set; }

    /// <summary>Fecha mesmo com a janela na tela.</summary>
    public bool QuitEvenWhenWindowOpen { get; set; }

    /// <summary>Decide se as restrições escolhidas impedem a instalação automática agora.</summary>
    public bool IsBlocked(bool onBattery, bool batterySaver, bool metered) =>
        (SkipOnBattery && onBattery) || (SkipOnBatterySaver && batterySaver) || (SkipOnMetered && metered);

    /// <summary>
    /// URL HTTPS de <c>releases/latest</c> da API do GitHub (chave <c>update.releaseApiUrl</c>). <c>null</c> desabilita
    /// a atualização do aplicativo. A variável <c>WINPROVISION_RELEASE_API</c>, quando definida, tem prioridade.
    /// </summary>
    public string? ReleaseApiUrl { get; set; }

    /// <summary>Atualiza automaticamente só os pacotes marcados nas opções de instalação.</summary>
    public bool OnlyMarked { get; set; }
}

/// <summary>Notificações nativas do Windows (BLOCO-22).</summary>
public sealed record NotificationSettings
{
    public bool Enabled { get; set; } = true;

    /// <summary><c>all</c> notifica todos os eventos; <c>errors</c> apenas falhas.</summary>
    public string Level { get; set; } = "all";

    /// <summary>Avisa sobre atualizações disponíveis ou aplicadas.</summary>
    public bool Updates { get; set; } = true;

    /// <summary>Avisa quando uma operação falha.</summary>
    public bool Errors { get; set; } = true;

    /// <summary>Avisa quando as operações terminam com sucesso. Desligado para não incomodar.</summary>
    public bool Success { get; set; }

    /// <summary>Aviso silencioso quando começam operações. Desligado para não incomodar.</summary>
    public bool Progress { get; set; }
}

/// <summary>Limites do log em arquivo para proteger o SSD (BLOCO-21).</summary>
public sealed record LogSettings
{
    /// <summary>Tamanho máximo de cada arquivo de log ativo, em megabytes (1 a 100).</summary>
    public int MaxMegabytes { get; set; } = 5;

    /// <summary>Quantidade de arquivos rotacionados mantidos (0 a 10).</summary>
    public int BackupCount { get; set; } = 1;

    /// <summary>Troca o nome do usuário por <c>****</c> nos registros.</summary>
    public bool RedactUsername { get; set; }
}

/// <summary>Backup da lista de pacotes (nuvem e local). O token do GitHub não entra aqui.</summary>
public sealed record CloudBackupSettings
{
    /// <summary>Envia o backup ao Gist automaticamente.</summary>
    public bool CloudEnabled { get; set; }

    /// <summary>Grava o backup local automaticamente.</summary>
    public bool LocalEnabled { get; set; }

    /// <summary>Pasta do backup local; <c>null</c> usa <c>Documentos\WinProvision</c>.</summary>
    public string? LocalDirectory { get; set; }

    /// <summary>Nome do arquivo sem extensão; <c>null</c> usa o nome do computador.</summary>
    public string? LocalFileName { get; set; }

    /// <summary>Um arquivo por backup, com data e hora no nome.</summary>
    public bool Timestamping { get; set; }

    /// <summary>Quantos backups com data manter; 0 mantém todos.</summary>
    public int MaxLocalBackups { get; set; }
}
