using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;

namespace WinProvision.Contracts.Updates;

/// <summary>Situação de uma atualização de pacote dentro de uma execução automática.</summary>
public enum PackageUpdateStatus
{
    Applied = 0,
    /// <summary>Pacote presente em <c>IgnoredPackages</c>; nunca é atualizado automaticamente.</summary>
    Skipped = 1,
    Failed = 2
}

/// <summary>Resultado de uma tentativa de atualização automática de um pacote.</summary>
public sealed record PackageUpdateOutcome(
    PackageIdentity Identity,
    string Name,
    string InstalledVersion,
    PackageUpdateStatus Status,
    string? Message = null);

/// <summary>Release publicado do WinProvision. <see cref="Sha256"/> é obrigatório para qualquer instalação.</summary>
public sealed record AppRelease(
    string Version,
    Uri DownloadUrl,
    string? Sha256,
    long? SizeBytes,
    string? Notes = null);

/// <summary>Resultado de <c>self-update --check</c>.</summary>
public sealed record AppUpdateCheck(
    string CurrentVersion,
    string? LatestVersion,
    bool UpdateAvailable,
    AppRelease? Release);

/// <summary>Atualização automática de pacotes instalados (tarefa <c>AutoUpdatePackages</c>).</summary>
public interface IPackageAutoUpdater
{
    Task<OperationResult<IReadOnlyList<PackageUpdateOutcome>>> RunAsync(CancellationToken cancellationToken = default);
}

/// <summary>Verificação e aplicação de novas versões do próprio WinProvision (tarefa <c>SelfUpdate</c>).</summary>
public interface IAppSelfUpdater
{
    Task<OperationResult<AppUpdateCheck>> CheckAsync(CancellationToken cancellationToken = default);

    /// <summary>Baixa e valida o novo binário e agenda a troca fora do processo atual.</summary>
    Task<OperationResult> ApplyAsync(CancellationToken cancellationToken = default);
}

/// <summary>Estado do sistema que impede trocar o binário do WinProvision.</summary>
public enum UpdateActivityState
{
    Idle = 0,
    /// <summary>Outra instância do <c>winprovision.exe</c> está em execução.</summary>
    OtherWinProvisionRunning = 1,
    /// <summary>O instalador do Windows (<c>Global\_MSIExecute</c>) está ocupado.</summary>
    InstallerBusy = 2,
    /// <summary>Não foi possível consultar; tratado como ocupado por segurança.</summary>
    Unknown = 3
}

/// <summary>Consulta a atividade do sistema. Implementação nativa fica em Core.</summary>
public interface IUpdateActivityProbe
{
    UpdateActivityState Query();
}
