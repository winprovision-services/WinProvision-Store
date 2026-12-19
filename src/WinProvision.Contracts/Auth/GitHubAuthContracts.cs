using WinProvision.Contracts.Operations;

namespace WinProvision.Contracts.Auth;

public enum GitHubAuthState
{
    SignedOut,
    AwaitingUser,
    SignedIn,
}

public sealed record GitHubUserProfile(string Login, string? Name = null, string? AvatarUrl = null);

/// <summary>Sessão salva. <see cref="AccessToken"/> nunca entra em <see cref="ToString"/>, mensagens ou log.</summary>
public sealed record GitHubAuthSession(string AccessToken, string Scope, GitHubUserProfile User, DateTimeOffset CreatedAt)
{
    public override string ToString() => $"GitHubAuthSession {{ User = {User.Login}, Scope = {Scope} }}";
}

/// <summary>Código do Device Flow. Só o <see cref="UserCode"/> é mostrado; o <see cref="DeviceCode"/> é segredo.</summary>
public sealed record GitHubDeviceCode(
    string DeviceCode, string UserCode, Uri VerificationUri, int IntervalSeconds, DateTimeOffset ExpiresAt)
{
    public override string ToString() => $"GitHubDeviceCode {{ UserCode = {UserCode}, ExpiresAt = {ExpiresAt:O} }}";
}

/// <summary>Login no GitHub por OAuth Device Flow, compartilhado por todos os módulos.</summary>
public interface IGitHubAuthService
{
    /// <summary>O build (ou o ambiente) informa o <c>client_id</c> do OAuth App.</summary>
    bool IsConfigured { get; }

    /// <summary>Estado da sessão, sem usar a rede.</summary>
    Task<OperationResult<GitHubAuthState>> GetStateAsync(CancellationToken cancellationToken = default);

    Task<OperationResult<GitHubDeviceCode>> BeginSignInAsync(CancellationToken cancellationToken = default);

    /// <summary>Espera o usuário autorizar o código e salva a sessão.</summary>
    Task<OperationResult<GitHubUserProfile>> CompleteSignInAsync(GitHubDeviceCode code, CancellationToken cancellationToken = default);

    Task<OperationResult<string>> GetTokenAsync(CancellationToken cancellationToken = default);

    /// <summary>Perfil guardado na sessão (sem rede). Com <paramref name="refresh"/>, consulta a API.</summary>
    Task<OperationResult<GitHubUserProfile>> GetProfileAsync(bool refresh = false, CancellationToken cancellationToken = default);

    /// <summary>Foto do perfil (sem token). Falhas devolvem <c>null</c>: a foto é só enfeite.</summary>
    Task<byte[]?> GetAvatarAsync(string url, CancellationToken cancellationToken = default);

    Task<OperationResult> SignOutAsync(CancellationToken cancellationToken = default);

    /// <summary>A API respondeu 401 a <paramref name="token"/>: apaga a sessão, se ainda for a mesma.</summary>
    Task InvalidateAsync(string token, CancellationToken cancellationToken = default);
}

public interface IGitHubSessionStore
{
    /// <summary>Sem sessão salva (ou ilegível neste usuário) resulta em <c>Ok(null)</c>.</summary>
    Task<OperationResult<GitHubAuthSession?>> LoadAsync(CancellationToken cancellationToken = default);

    Task<OperationResult> SaveAsync(GitHubAuthSession session, CancellationToken cancellationToken = default);

    Task<OperationResult> ClearAsync(CancellationToken cancellationToken = default);
}
