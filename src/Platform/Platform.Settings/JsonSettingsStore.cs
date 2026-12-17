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

    /// <summary>Preferências guardadas ao lado do <c>settings.json</c>. Segredos, históricos e caches ficam de fora.</summary>
    public static readonly IReadOnlyList<string> CompanionFiles =
        ["managers.json", "install-options.json", "ignored-updates.json", "schedule.json", "git-repositories.json"];

    private const string BundleFormat = "winprovision-settings";
    private const long MaxBundleBytes = 8 * MaxDocumentBytes;

    private string Companion(string name) => Path.Combine(Path.GetDirectoryName(_filePath)!, name);

    /// <summary>Grava um único JSON com o <c>settings.json</c> e os arquivos de <see cref="CompanionFiles"/>.</summary>
    public async Task<OperationResult> ExportAsync(string destinationPath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        var current = await LoadAsync(cancellationToken);
        if (!current.IsSuccess || current.Value is null)
            return current;

        var fullPath = Path.GetFullPath(destinationPath);
        try
        {
            using var buffer = new MemoryStream();
            using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                writer.WriteString("format", BundleFormat);
                writer.WriteNumber("version", 1);
                writer.WriteStartObject("files");
                writer.WritePropertyName("settings.json");
                JsonSerializer.Serialize(writer, current.Value, PlatformJsonContext.Default.AppSettings);
                foreach (var name in CompanionFiles)
                {
                    var path = Companion(name);
                    if (!File.Exists(path))
                        continue;

                    if (new FileInfo(path).Length > MaxDocumentBytes)
                        return OperationResult.Fail(OperationErrorCode.InvalidArgument, $"{name} é grande demais para exportar.");

                    using var document = JsonDocument.Parse(await File.ReadAllBytesAsync(path, cancellationToken));
                    writer.WritePropertyName(name);
                    document.RootElement.WriteTo(writer);
                }

                writer.WriteEndObject();
                writer.WriteEndObject();
            }

            await AtomicFile.WriteAsync(fullPath, buffer.ToArray(), cancellationToken);
            return OperationResult.Ok($"configuração gravada em {fullPath}.");
        }
        catch (JsonException ex)
        {
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, $"há um arquivo de preferências com JSON inválido: {ex.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResult.Fail(OperationErrorCode.Unknown, $"não foi possível exportar a configuração: {ex.Message}");
        }
    }

    /// <summary>
    /// Aceita o pacote de <see cref="ExportAsync"/> e o formato antigo (só o <c>settings.json</c>). Tudo é validado
    /// antes da primeira gravação, e um arquivo importado nunca liga argumentos personalizados nem comandos pré/pós.
    /// </summary>
    public async Task<OperationResult<AppSettings>> ImportAsync(string sourcePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        var fullPath = Path.GetFullPath(sourcePath);
        if (!File.Exists(fullPath))
            return OperationResults.Fail<AppSettings>(OperationErrorCode.InvalidArgument, "arquivo de configuração não encontrado.");

        var companions = new List<(string Name, byte[] Content)>();
        AppSettings? settings;
        try
        {
            if (new FileInfo(fullPath).Length > MaxBundleBytes)
                return OperationResults.Fail<AppSettings>(OperationErrorCode.InvalidArgument, "arquivo de configuração grande demais.");

            using var document = JsonDocument.Parse(await File.ReadAllBytesAsync(fullPath, cancellationToken));
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("format", out var format))
            {
                if (format.ValueKind != JsonValueKind.String || format.GetString() != BundleFormat
                    || !root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number || version.GetInt32() != 1
                    || !root.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Object
                    || !files.TryGetProperty("settings.json", out var main))
                {
                    return OperationResults.Fail<AppSettings>(OperationErrorCode.InvalidArgument, "pacote de configurações não reconhecido.");
                }

                settings = main.Deserialize(PlatformJsonContext.Default.AppSettings);
                foreach (var name in CompanionFiles)
                {
                    if (!files.TryGetProperty(name, out var content))
                        continue;

                    if (content.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
                        return OperationResults.Fail<AppSettings>(OperationErrorCode.InvalidArgument, $"conteúdo inválido em {name}.");

                    companions.Add((name, System.Text.Encoding.UTF8.GetBytes(content.GetRawText())));
                }
            }
            else
            {
                settings = root.Deserialize(PlatformJsonContext.Default.AppSettings);
            }
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            return OperationResults.Fail<AppSettings>(OperationErrorCode.InvalidArgument, $"JSON de configuração inválido: {ex.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResults.Fail<AppSettings>(OperationErrorCode.Unknown, $"não foi possível ler a configuração: {ex.Message}");
        }

        if (settings is null)
            return OperationResults.Fail<AppSettings>(OperationErrorCode.InvalidArgument, "o JSON de configuração está vazio.");

        var validation = SettingCatalog.Validate(settings);
        if (!validation.IsSuccess)
            return OperationResults.Fail<AppSettings>(OperationErrorCode.InvalidArgument, validation.Message ?? "configuração inválida.");

        var currentSettings = (await LoadAsync(cancellationToken)).Value;
        var current = currentSettings?.InstallOptions ?? new InstallOptionsSettings();
        var currentManagers = currentSettings?.Managers ?? new ManagerSettings();
        var allowManagerPaths = settings.Managers.AllowCustomPaths && currentManagers.AllowCustomPaths;
        settings = settings with
        {
            InstallOptions = settings.InstallOptions with
            {
                AllowCustomArguments = settings.InstallOptions.AllowCustomArguments && current.AllowCustomArguments,
                AllowPrePostCommands = settings.InstallOptions.AllowPrePostCommands && current.AllowPrePostCommands,
                AllowImportingArguments = settings.InstallOptions.AllowImportingArguments && current.AllowImportingArguments,
                AllowImportingCommands = settings.InstallOptions.AllowImportingCommands && current.AllowImportingCommands,
                ForceKillProcesses = settings.InstallOptions.ForceKillProcesses && current.ForceKillProcesses,
            },
            // Caminhos de executáveis também são restritos: sem a permissão local, o arquivo importado não os traz.
            Managers = allowManagerPaths
                ? settings.Managers
                : new ManagerSettings(),
        };

        // As opções restritas entram primeiro, antes das opções de instalação importadas.
        var saved = await SaveAsync(settings, cancellationToken);
        if (!saved.IsSuccess)
            return OperationResults.Fail<AppSettings>(saved.ErrorCode, saved.Message ?? "falha ao aplicar a configuração importada.");

        try
        {
            foreach (var (name, content) in companions)
                await AtomicFile.WriteAsync(Companion(name), content, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResults.Fail<AppSettings>(OperationErrorCode.Unknown, $"importação incompleta: {ex.Message}");
        }

        return OperationResults.Ok(settings, $"configurações importadas de {fullPath}.");
    }

    public async Task<OperationResult> ResetAsync(CancellationToken cancellationToken = default)
    {
        var saved = await SaveAsync(new AppSettings(), cancellationToken);
        if (!saved.IsSuccess)
            return saved;

        try
        {
            foreach (var name in CompanionFiles)
                File.Delete(Companion(name));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResult.Fail(OperationErrorCode.Unknown, $"redefinição incompleta: {ex.Message}");
        }

        return saved;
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
