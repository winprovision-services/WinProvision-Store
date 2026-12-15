using System.Text.Json;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Security;
using WinProvision.Contracts.Settings;
using WinProvision.Core.Security;

namespace WinProvision.Platform.Settings;

/// <summary>
/// Segredos do usuário em um único arquivo (<c>secure.dat</c>): um dicionário JSON cifrado por DPAPI.
/// Nomes e valores nunca aparecem em mensagens de erro ou de log.
/// </summary>
public sealed class DpapiSecureSettingsStore : ISecureSettingsStore, IDisposable
{
    /// <summary>Limite de tamanho do arquivo cifrado (protege a RAM).</summary>
    public const long MaxDocumentBytes = 256 * 1024;

    private readonly string _filePath;
    private readonly IDataProtector _protector;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public DpapiSecureSettingsStore(string filePath)
        : this(filePath, new DpapiDataProtector())
    {
    }

    public DpapiSecureSettingsStore(string filePath, IDataProtector protector)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(protector);
        _filePath = Path.GetFullPath(filePath);
        _protector = protector;
    }

    public async Task<OperationResult<string?>> GetSecretAsync(string name, CancellationToken cancellationToken = default)
    {
        if (!IsValidName(name))
            return OperationResults.Fail<string?>(OperationErrorCode.InvalidArgument, InvalidNameMessage);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var loaded = await LoadAsync(cancellationToken);
            if (!loaded.IsSuccess || loaded.Value is null)
                return OperationResults.Fail<string?>(loaded.ErrorCode, loaded.Message ?? "falha ao ler segredos.");

            return OperationResults.Ok<string?>(loaded.Value.TryGetValue(name, out var value) ? value : null);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult> SetSecretAsync(string name, string value, CancellationToken cancellationToken = default)
    {
        if (!IsValidName(name))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, InvalidNameMessage);
        ArgumentNullException.ThrowIfNull(value);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var loaded = await LoadAsync(cancellationToken);
            if (!loaded.IsSuccess || loaded.Value is null)
                return OperationResult.Fail(loaded.ErrorCode, loaded.Message ?? "falha ao ler segredos.");

            loaded.Value[name] = value;
            return await SaveAsync(loaded.Value, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OperationResult> RemoveSecretAsync(string name, CancellationToken cancellationToken = default)
    {
        if (!IsValidName(name))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, InvalidNameMessage);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var loaded = await LoadAsync(cancellationToken);
            if (!loaded.IsSuccess || loaded.Value is null)
                return OperationResult.Fail(loaded.ErrorCode, loaded.Message ?? "falha ao ler segredos.");

            if (!loaded.Value.Remove(name))
                return OperationResult.Ok();

            return await SaveAsync(loaded.Value, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private const string InvalidNameMessage = "nome de segredo inválido (use 1 a 64 letras, dígitos, '.', '_' ou '-').";

    private static bool IsValidName(string? name) =>
        name is { Length: > 0 and <= 64 } && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    private async Task<OperationResult<Dictionary<string, string>>> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
            return OperationResults.Ok(new Dictionary<string, string>(StringComparer.Ordinal));

        try
        {
            if (new FileInfo(_filePath).Length > MaxDocumentBytes)
                return OperationResults.Fail<Dictionary<string, string>>(OperationErrorCode.InvalidArgument, "arquivo de segredos maior que o limite.");

            var cipher = await File.ReadAllBytesAsync(_filePath, cancellationToken);
            var plain = _protector.Unprotect(cipher);
            if (!plain.IsSuccess || plain.Value is null)
                return OperationResults.Fail<Dictionary<string, string>>(plain.ErrorCode, plain.Message ?? "falha ao decifrar segredos.");

            var values = JsonSerializer.Deserialize(plain.Value, PlatformJsonContext.Default.DictionaryStringString)
                         ?? new Dictionary<string, string>(StringComparer.Ordinal);
            return OperationResults.Ok(new Dictionary<string, string>(values, StringComparer.Ordinal));
        }
        catch (JsonException)
        {
            return OperationResults.Fail<Dictionary<string, string>>(OperationErrorCode.InvalidArgument, "conteúdo de segredos corrompido.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResults.Fail<Dictionary<string, string>>(OperationErrorCode.Unknown, $"não foi possível ler os segredos: {ex.Message}");
        }
    }

    private async Task<OperationResult> SaveAsync(Dictionary<string, string> values, CancellationToken cancellationToken)
    {
        try
        {
            var plain = JsonSerializer.SerializeToUtf8Bytes(values, PlatformJsonContext.Default.DictionaryStringString);
            var cipher = _protector.Protect(plain);
            if (!cipher.IsSuccess || cipher.Value is null)
                return OperationResult.Fail(cipher.ErrorCode, cipher.Message ?? "falha ao cifrar segredos.");

            await AtomicFile.WriteAsync(_filePath, cipher.Value, cancellationToken);
            return OperationResult.Ok();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResult.Fail(OperationErrorCode.Unknown, $"não foi possível gravar os segredos: {ex.Message}");
        }
    }
}
