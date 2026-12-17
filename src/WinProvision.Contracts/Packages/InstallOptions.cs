// Modelo portado de UniGetUI.PackageEngine.Serializable/InstallOptions.cs — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
using WinProvision.Contracts.Operations;

namespace WinProvision.Contracts.Packages;

/// <summary>
/// Opções de instalação, atualização e desinstalação de um pacote (ou o padrão de um gerenciador).
/// As propriedades fora do construtor usam <c>set</c>: o gerador do System.Text.Json perde os padrões de <c>init</c>.
/// Só tipos de valor e texto, para a igualdade do record dizer se as opções diferem do padrão.
/// </summary>
/// <param name="Version">Versão exata a instalar; nulo instala a mais recente.</param>
/// <param name="Scope">Escopo pedido ao provedor.</param>
/// <param name="Silent">Sem interface do instalador (padrão).</param>
/// <param name="Force">Repete a operação mesmo que o provedor a considere desnecessária.</param>
/// <param name="CustomArguments">Argumentos repassados ao instalador (<c>--custom</c>/<c>--params</c>).</param>
public sealed record InstallOptions(
    string? Version = null,
    PackageScope Scope = PackageScope.Default,
    bool Silent = true,
    bool Force = false,
    string? CustomArguments = null)
{
    public static InstallOptions Default { get; } = new();

    public bool RunElevated { get; set; }
    public bool SkipHashCheck { get; set; }
    public bool PreRelease { get; set; }

    /// <summary>Remove os dados do pacote na desinstalação.</summary>
    public bool RemoveData { get; set; }

    /// <summary><c>x86</c>, <c>x64</c> ou <c>arm64</c>; nulo deixa o provedor escolher.</summary>
    public string? Architecture { get; set; }

    /// <summary>Pasta de instalação; aceita <c>%PACKAGE%</c>, <c>%NAME%</c> e variáveis de ambiente.</summary>
    public string? InstallLocation { get; set; }

    public bool UninstallBeforeUpdate { get; set; }

    /// <summary>Argumentos crus acrescentados à linha de comando do gerenciador, por operação.</summary>
    public string? InstallParameters { get; set; }
    public string? UpdateParameters { get; set; }
    public string? UninstallParameters { get; set; }

    public string? PreInstallCommand { get; set; }
    public string? PostInstallCommand { get; set; }
    public string? PreUpdateCommand { get; set; }
    public string? PostUpdateCommand { get; set; }
    public string? PreUninstallCommand { get; set; }
    public string? PostUninstallCommand { get; set; }

    public bool AbortOnPreInstallFail { get; set; } = true;
    public bool AbortOnPreUpdateFail { get; set; } = true;
    public bool AbortOnPreUninstallFail { get; set; } = true;

    /// <summary>Processos (separados por vírgula) encerrados antes da operação.</summary>
    public string? KillBeforeOperation { get; set; }

    /// <summary>
    /// <c>true</c> segue o padrão do gerenciador; <c>false</c> usa as opções do pacote mesmo que sejam iguais ao padrão;
    /// nulo (arquivos antigos) decide pela existência da entrada.
    /// </summary>
    public bool? FollowDefaults { get; set; }

    /// <summary>Na atualização, remove as versões anteriores (<c>--uninstall-previous</c> do WinGet).</summary>
    public bool UninstallPreviousVersions { get; set; }

    /// <summary>Marcado para a atualização automática, quando ela está limitada aos pacotes marcados.</summary>
    public bool AutoUpdate { get; set; }

    public bool SkipMinorUpdates { get; set; }

    /// <summary>Componente da versão (2 a 4) a partir do qual a mudança conta como menor.</summary>
    public int SkipMinorUpdatesLevel { get; set; } = DefaultSkipMinorLevel;

    public bool SkipMajorUpdates { get; set; }

    public const int DefaultSkipMinorLevel = 2;

    /// <summary>Se a atualização de <paramref name="installed"/> para <paramref name="available"/> deve ser escondida.</summary>
    public bool SkipsUpdate(string? installed, string? available)
    {
        var changed = HighestChangedComponent(installed, available);
        return (SkipMinorUpdates && changed >= Math.Clamp(SkipMinorUpdatesLevel, 2, 4)) || (SkipMajorUpdates && changed == 1);
    }

    // Posição (a partir de 1) do primeiro número diferente; 0 quando não dá para comparar.
    private static int HighestChangedComponent(string? installed, string? available)
    {
        var from = Numbers(installed);
        var to = Numbers(available);
        if (from.Count == 0 || to.Count == 0)
            return 0;

        for (var i = 0; i < Math.Max(from.Count, to.Count); i++)
        {
            if ((i < from.Count ? from[i] : "").PadLeft(20, '0') != (i < to.Count ? to[i] : "").PadLeft(20, '0'))
                return i + 1;
        }

        return 0;
    }

    private static List<string> Numbers(string? version)
    {
        List<string> numbers = [];
        var start = -1;
        var text = version ?? "";
        for (var i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && char.IsAsciiDigit(text[i]))
                start = start < 0 ? i : start;
            else if (start >= 0)
            {
                numbers.Add(text[start..i].TrimStart('0'));
                start = -1;
            }
        }

        return numbers;
    }

    public InstallRequest ToInstallRequest(PackageIdentity identity) =>
        new(identity, Trimmed(Version), Scope, Silent, Trimmed(CustomArguments), Force)
        {
            RunElevated = RunElevated,
            SkipHashCheck = SkipHashCheck,
            PreRelease = PreRelease,
            Architecture = Trimmed(Architecture),
            InstallLocation = Trimmed(InstallLocation),
            Options = this,
        };

    public UninstallRequest ToUninstallRequest(PackageIdentity identity) =>
        new(identity, Silent: Silent) { RunElevated = RunElevated, RemoveData = RemoveData, Options = this };

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public enum PackageOperationKind
{
    Install = 0,
    Update = 1,
    Uninstall = 2,
}

/// <summary>Opções salvas: por pacote, herdando o padrão do gerenciador.</summary>
public interface IInstallOptionsStore
{
    /// <summary>Opções do pacote; sem entrada própria, as do gerenciador.</summary>
    InstallOptions Load(string providerId, string packageId);

    /// <summary>Opções iguais às do gerenciador removem a entrada do pacote.</summary>
    void Save(string providerId, string packageId, InstallOptions options);
}

/// <summary>Aplica as opções a um pedido e executa o que roda em volta dele (processos a encerrar, comandos).</summary>
public interface IInstallOptionsPipeline
{
    /// <summary>Completa o pedido com as opções dele (ou as salvas) e aplica a política de segurança.</summary>
    Task<InstallRequest> ResolveAsync(InstallRequest request, PackageOperationKind kind, string packageName, CancellationToken cancellationToken);

    Task<UninstallRequest> ResolveAsync(UninstallRequest request, string packageName, CancellationToken cancellationToken);

    /// <summary>Antes da operação. Uma falha aqui a cancela.</summary>
    Task<OperationResult> RunBeforeAsync(InstallOptions options, PackageOperationKind kind, IProgress<OperationProgress>? progress, CancellationToken cancellationToken);

    /// <summary>Depois de uma operação bem-sucedida.</summary>
    Task RunAfterAsync(InstallOptions options, PackageOperationKind kind, IProgress<OperationProgress>? progress, CancellationToken cancellationToken);
}
