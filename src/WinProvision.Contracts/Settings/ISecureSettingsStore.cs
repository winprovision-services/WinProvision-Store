using WinProvision.Contracts.Operations;

namespace WinProvision.Contracts.Settings;

/// <summary>
/// Segredos do usuário (ex.: token do GitHub) cifrados por usuário do Windows. Nunca são gravados em
/// <see cref="ISettingsStore"/>, nunca entram em exportações e nunca são registrados em log.
/// </summary>
public interface ISecureSettingsStore
{
    /// <summary>Valor do segredo, ou <c>null</c> quando não existe. Falha apenas em erro de E/S ou de decifragem.</summary>
    Task<OperationResult<string?>> GetSecretAsync(string name, CancellationToken cancellationToken = default);

    Task<OperationResult> SetSecretAsync(string name, string value, CancellationToken cancellationToken = default);

    /// <summary>Remove o segredo. Ausente não é erro.</summary>
    Task<OperationResult> RemoveSecretAsync(string name, CancellationToken cancellationToken = default);
}
