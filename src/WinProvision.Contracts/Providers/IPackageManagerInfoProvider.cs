namespace WinProvision.Contracts.Providers;

/// <summary>Executável e versão do gerenciador, para a tela Gerenciadores. Caminho nulo quando não encontrado.</summary>
public sealed record ManagerExecutableInfo(string? ExecutablePath, string Version);

/// <summary>Optional capability: tells which executable a provider uses and its version.</summary>
public interface IPackageManagerInfoProvider
{
    Task<ManagerExecutableInfo> GetManagerInfoAsync(CancellationToken cancellationToken = default);
}
