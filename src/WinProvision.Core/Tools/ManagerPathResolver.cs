using WinProvision.Contracts.Settings;

namespace WinProvision.Core.Tools;

/// <summary>
/// Caminho do executável de um gerenciador escolhido pelo usuário (Direitos de administrador → "Permitir alterar os
/// caminhos dos executáveis"). Devolve <c>null</c> quando a opção está desligada, não há caminho salvo ou o arquivo
/// não existe: quem chama, então, usa o executável que encontrou sozinho. A validação própria de cada provedor
/// (assinatura do <c>choco.exe</c>, por exemplo) continua valendo sobre o caminho devolvido.
/// </summary>
public interface IManagerPathResolver
{
    Task<string?> GetCustomPathAsync(string managerId, CancellationToken cancellationToken = default);

    /// <summary>Versão síncrona, para trechos que ainda localizam o executável sem <c>await</c>. A leitura é de um arquivo pequeno.</summary>
    string? GetCustomPath(string managerId);
}

/// <summary>Resolvedor sobre <c>settings.json</c>. Configuração ilegível equivale a "sem caminho personalizado".</summary>
public sealed class SettingsManagerPathResolver(ISettingsStore settings, Func<string, bool>? fileExists = null) : IManagerPathResolver
{
    private readonly ISettingsStore _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    private readonly Func<string, bool> _fileExists = fileExists ?? File.Exists;

    public async Task<string?> GetCustomPathAsync(string managerId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(managerId))
            return null;

        var loaded = await _settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (!loaded.IsSuccess || loaded.Value is not { Managers: { AllowCustomPaths: true } managers })
            return null;

        if (!managers.Paths.TryGetValue(managerId, out var path) || string.IsNullOrWhiteSpace(path))
            return null;

        // Só caminhos absolutos: um nome solto seria procurado no diretório atual ou no PATH.
        return Path.IsPathFullyQualified(path) && _fileExists(path) ? path : null;
    }

    // Task.Run tira a leitura do contexto de sincronização da interface, evitando impasse ao esperar o resultado.
    public string? GetCustomPath(string managerId) =>
        Task.Run(() => GetCustomPathAsync(managerId)).GetAwaiter().GetResult();
}

/// <summary>Sem personalização: usado quando não há armazenamento de configurações (testes e CLI mínima).</summary>
public sealed class NoManagerPathResolver : IManagerPathResolver
{
    public static readonly NoManagerPathResolver Instance = new();

    public Task<string?> GetCustomPathAsync(string managerId, CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);

    public string? GetCustomPath(string managerId) => null;
}
