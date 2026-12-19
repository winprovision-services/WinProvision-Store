namespace WinProvision.Platform.GitHubAuth;

public static partial class GitHubOAuthClient
{
    /// <summary>A variável de ambiente <c>WINPROVISION_GITHUB_CLIENT_ID</c> tem prioridade sobre o valor do build.</summary>
    public static string ClientIdFromBuildOrEnvironment() =>
        Environment.GetEnvironmentVariable("WINPROVISION_GITHUB_CLIENT_ID") is { } value && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : BuildClientId;
}
