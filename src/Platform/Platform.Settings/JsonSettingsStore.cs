using System.Text.Json;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;

namespace WinProvision.Platform.Settings;

/// <summary>
/// Preferências em JSON (<c>%LOCALAPPDATA%\WinProvision\settings.json</c> por padrão). Leitura e escrita limitadas em
/// tamanho para proteger a RAM, escrita atômica para não corromper o arquivo e validação em toda entrada.
/// </summary>
public sealed class JsonSettingsStore : ISettingsStore
{
    /// <summary>Teto de tamanho para qualquer documento de configuração lido.</summary>
    public const long MaxDocumentBytes = 1024 * 1024;

    private readonly string _filePath;

    public JsonSettingsStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = Path.GetFullPath(filePath);
    }

    public string FilePath => _filePath;

    public async Task<OperationResult<AppSettings>> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_filePath))
            return OperationResults.Ok(new AppSettings());

        return await ReadDocumentAsync(_filePath, cancellationToken);
    }

    public async Task<OperationResult> SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var validation = SettingCatalog.Validate(settings);
        if (!validation.IsSuccess)
            return validation;

        return await WriteDocumentAsync(_filePath, settings, cancellationToken);
    }

    public async Task<OperationResult> ExportAsync(string destinationPath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        var current = await LoadAsync(cancellationToken);
        if (!current.IsSuccess || current.Value is null)
            return current;

        return await WriteDocumentAsync(Path.GetFullPath(destinationPath), current.Value, cancellationToken);
    }

    public async Task<OperationResult<AppSettings>> ImportAsync(string sourcePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        var fullPath = Path.GetFullPath(sourcePath);
        if (!File.Exists(fullPath))
            return OperationResults.Fail<AppSettings>(OperationErrorCode.InvalidArgument, "arquivo de configuração não encontrado.");

        var imported = await ReadDocumentAsync(fullPath, cancellationToken);
        if (!imported.IsSuccess || imported.Value is null)
            return imported;

        var saved = await SaveAsync(imported.Value, cancellationToken);
        return saved.IsSuccess
            ? OperationResults.Ok(imported.Value, $"configurações importadas de {fullPath}.")
            : OperationResults.Fail<AppSettings>(saved.ErrorCode, saved.Message ?? "falha ao aplicar a configuração importada.");
    }

    private static async Task<OperationResult<AppSettings>> ReadDocumentAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var length = new FileInfo(path).Length;
            if (length > MaxDocumentBytes)
                return OperationResults.Fail<AppSettings>(OperationErrorCode.InvalidArgument,
                    $"arquivo de configuração maior que {MaxDocumentBytes / 1024} KB.");

            var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
            var settings = JsonSerializer.Deserialize(bytes, PlatformJsonContext.Default.AppSettings);
            if (settings is null)
                return OperationResults.Fail<AppSettings>(OperationErrorCode.InvalidArgument, "o JSON de configuração está vazio.");

            var validation = SettingCatalog.Validate(settings);
            return validation.IsSuccess
                ? OperationResults.Ok(settings)
                : OperationResults.Fail<AppSettings>(OperationErrorCode.InvalidArgument, validation.Message ?? "configuração inválida.");
        }
        catch (JsonException ex)
        {
            return OperationResults.Fail<AppSettings>(OperationErrorCode.InvalidArgument, $"JSON de configuração inválido: {ex.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResults.Fail<AppSettings>(OperationErrorCode.Unknown, $"não foi possível ler a configuração: {ex.Message}");
        }
    }

    private static async Task<OperationResult> WriteDocumentAsync(string path, AppSettings settings, CancellationToken cancellationToken)
    {
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(settings, PlatformJsonContext.Default.AppSettings);
            await AtomicFile.WriteAsync(path, bytes, cancellationToken);
            return OperationResult.Ok($"configuração gravada em {path}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResult.Fail(OperationErrorCode.Unknown, $"não foi possível gravar a configuração: {ex.Message}");
        }
    }
}
