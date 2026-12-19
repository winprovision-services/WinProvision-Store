using System.Text.Json;
using WinProvision.Contracts.Auth;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Security;

namespace WinProvision.Platform.GitHubAuth;

/// <summary>
/// Sessão do GitHub cifrada com DPAPI (usuário atual), por padrão em
/// <c>%LOCALAPPDATA%\WinProvision\auth\github-session.dat</c>. O token nunca vai ao disco em texto puro.
/// </summary>
public sealed class DpapiGitHubSessionStore : IGitHubSessionStore
{
    private const long MaxFileBytes = 64 * 1024;

    private readonly string _filePath;
    private readonly IDataProtector _protector;

    public DpapiGitHubSessionStore(string filePath, IDataProtector protector)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = Path.GetFullPath(filePath);
        _protector = protector ?? throw new ArgumentNullException(nameof(protector));
    }

    public async Task<OperationResult<GitHubAuthSession?>> LoadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var file = new FileInfo(_filePath);
            if (!file.Exists || file.Length is 0 or > MaxFileBytes)
                return OperationResults.Ok<GitHubAuthSession?>(null);

            var plain = _protector.Unprotect(await File.ReadAllBytesAsync(_filePath, cancellationToken).ConfigureAwait(false));
            if (!plain.IsSuccess || plain.Value is null)
                return OperationResults.Ok<GitHubAuthSession?>(null);

            var session = JsonSerializer.Deserialize(plain.Value, GitHubAuthJsonContext.Default.GitHubAuthSession);
            return OperationResults.Ok(session is { AccessToken.Length: > 0, User.Login.Length: > 0 } ? session : null);
        }
        catch (JsonException)
        {
            return OperationResults.Ok<GitHubAuthSession?>(null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResults.Fail<GitHubAuthSession?>(OperationErrorCode.Unknown, "não foi possível ler o login do GitHub.");
        }
    }

    public async Task<OperationResult> SaveAsync(GitHubAuthSession session, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        var cipher = _protector.Protect(JsonSerializer.SerializeToUtf8Bytes(session, GitHubAuthJsonContext.Default.GitHubAuthSession));
        if (!cipher.IsSuccess || cipher.Value is null)
            return OperationResult.Fail(cipher.ErrorCode, cipher.Message ?? "não foi possível cifrar o login.");

        var temporary = _filePath + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            await File.WriteAllBytesAsync(temporary, cipher.Value, cancellationToken).ConfigureAwait(false);
            File.Move(temporary, _filePath, overwrite: true);
            return OperationResult.Ok();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResult.Fail(OperationErrorCode.Unknown, "não foi possível salvar o login do GitHub.");
        }
    }

    public Task<OperationResult> ClearAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (File.Exists(_filePath))
                File.Delete(_filePath);
            if (File.Exists(_filePath + ".tmp"))
                File.Delete(_filePath + ".tmp");
            return Task.FromResult(OperationResult.Ok());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Task.FromResult(OperationResult.Fail(OperationErrorCode.Unknown, "não foi possível apagar o login do GitHub."));
        }
    }
}
