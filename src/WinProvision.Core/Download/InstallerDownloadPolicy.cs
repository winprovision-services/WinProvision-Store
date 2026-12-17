// Porte adaptado de UniGetUI.Core.Tools/InstallerDownloadLocation.cs — Copyright (c) 2025 Martí Climent — MIT License.
// Ver THIRD-PARTY-NOTICES.md (BLOCO-116).
using WinProvision.Contracts.Settings;

namespace WinProvision.Core.Download;

/// <summary>
/// Preferências de "Baixar instalador" (Operações de pacotes): pasta padrão e esquema de nome do arquivo. Configuração
/// ilegível equivale a "sem personalização".
/// </summary>
public interface IInstallerDownloadPolicy
{
    /// <summary>Pasta personalizada já existente (criada se possível); <c>null</c> quando não há ou não pôde ser criada.</summary>
    Task<string?> GetDirectoryAsync(CancellationToken cancellationToken = default);

    Task<InstallerNameScheme> GetSchemeAsync(CancellationToken cancellationToken = default);
}

public sealed class SettingsInstallerDownloadPolicy(ISettingsStore settings) : IInstallerDownloadPolicy
{
    private readonly ISettingsStore _settings = settings ?? throw new ArgumentNullException(nameof(settings));

    public async Task<string?> GetDirectoryAsync(CancellationToken cancellationToken = default)
    {
        var directory = (await LoadAsync(cancellationToken).ConfigureAwait(false))?.InstallerDownloadDirectory;
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory))
            return null;

        try
        {
            Directory.CreateDirectory(directory);
            return directory;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    public async Task<InstallerNameScheme> GetSchemeAsync(CancellationToken cancellationToken = default) =>
        InstallerFileNaming.ParseScheme((await LoadAsync(cancellationToken).ConfigureAwait(false))?.InstallerFileNameScheme)
        ?? InstallerNameScheme.PublisherName;

    private async Task<AppSettings?> LoadAsync(CancellationToken cancellationToken)
    {
        var loaded = await _settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        return loaded.IsSuccess ? loaded.Value : null;
    }
}

/// <summary>Sem personalização: usado quando não há armazenamento de configurações (testes e CLI mínima).</summary>
public sealed class NoInstallerDownloadPolicy : IInstallerDownloadPolicy
{
    public static readonly NoInstallerDownloadPolicy Instance = new();

    public Task<string?> GetDirectoryAsync(CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);

    public Task<InstallerNameScheme> GetSchemeAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(InstallerNameScheme.PublisherName);
}
