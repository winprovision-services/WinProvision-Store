using System.Globalization;
using System.Text.RegularExpressions;
using WinProvision.Contracts.Git;
using WinProvision.Contracts.Operations;

namespace WinProvision.Extensions.GitRepositories.Operations;

/// <summary>Clone por URL ou SSH, com progresso em tempo real e cancelamento que não deixa restos.</summary>
public sealed partial class GitCloneOperation(IGitProcessRunner processes)
{
    private static readonly TimeSpan CloneTimeout = TimeSpan.FromHours(2);

    [GeneratedRegex(@"^(?:remote: )?(?<stage>[A-Za-z][A-Za-z ]+):\s+(?<percent>\d{1,3})%")]
    private static partial Regex ProgressLine();

    [GeneratedRegex(@"^git@[A-Za-z0-9][A-Za-z0-9.\-]*:[^\s]+$")]
    private static partial Regex ScpAddress();

    /// <summary>Só <c>https</c>, <c>http</c>, <c>ssh</c> e <c>git@host:caminho</c>.</summary>
    public static bool IsValidUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || url.Any(char.IsControl) || url.Contains(' '))
            return false;
        if (ScpAddress().IsMatch(url))
            return true;
        return Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
            && uri.Scheme is "https" or "http" or "ssh"
            && uri.Host.Length > 0 && !uri.Host.StartsWith('-')
            && uri.AbsolutePath.Trim('/').Length > 0;
    }

    /// <summary>Nome da pasta que o clone vai criar; nulo quando não dá um nome seguro.</summary>
    public static string? RepositoryName(string url)
    {
        string path = url.Split('?', '#')[0].TrimEnd('/');
        string name = path[(path.LastIndexOfAny(['/', ':']) + 1)..];
        if (name.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            name = name[..^4];
        return name.Length == 0 || name is "." or ".." || name.EndsWith('.') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            ? null
            : name;
    }

    public static GitClonePlan Plan(GitCloneRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        string url = request.Url.Trim();
        if (!IsValidUrl(url) || RepositoryName(url) is not { } name)
            return new GitClonePlan(null, false, "informe uma URL https://, http://, ssh:// ou git@host:caminho.");
        if (string.IsNullOrWhiteSpace(request.ParentFolder) || !Path.IsPathFullyQualified(request.ParentFolder))
            return new GitClonePlan(null, false, "escolha a pasta local (caminho completo).");

        string destination = Path.Combine(Path.GetFullPath(request.ParentFolder), name);
        try
        {
            if (File.Exists(destination))
                return new GitClonePlan(destination, true, "já existe um arquivo com o nome do destino.");
            bool exists = Directory.Exists(destination);
            return exists && Directory.EnumerateFileSystemEntries(destination).Any()
                ? new GitClonePlan(destination, true, "a pasta de destino já existe e não está vazia.")
                : new GitClonePlan(destination, exists);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new GitClonePlan(destination, true, "não foi possível ler a pasta de destino: " + ex.Message);
        }
    }

    public async Task<OperationResult<string>> CloneAsync(GitCloneRequest request, IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        GitClonePlan plan = Plan(request);
        if (!plan.IsValid || plan.Destination is not { } destination)
            return OperationResults.Fail<string>(OperationErrorCode.InvalidArgument, plan.Error!);

        try
        {
            Directory.CreateDirectory(request.ParentFolder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResults.Fail<string>(OperationErrorCode.InvalidArgument, "não foi possível criar a pasta local: " + ex.Message);
        }

        List<string> arguments = ["clone", "--progress"];
        if (request.Submodules)
            arguments.Add("--recurse-submodules");
        // Depois de "--", nada da URL vira opção.
        arguments.AddRange(["--", request.Url.Trim(), destination]);

        // Só as últimas linhas: o diagnóstico fica no fim e o progresso pode ser enorme.
        var errors = new Queue<string>();
        OperationResult<int> run = await processes.RunAsync(
            new GitProcessRequest(request.ParentFolder, arguments, CloneTimeout), line =>
            {
                if (ParseProgress(line.Text) is { } step)
                {
                    progress?.Report(step);
                    return;
                }
                errors.Enqueue(line.Text);
                if (errors.Count > 40)
                    errors.Dequeue();
            }, cancellationToken).ConfigureAwait(false);

        if (run.IsSuccess && run.Value == 0)
            return OperationResults.Ok(destination);

        await RemovePartialAsync(destination, keepFolder: plan.DestinationExists).ConfigureAwait(false);
        if (run.Status == OperationStatus.Cancelled)
            return OperationResults.Cancelled<string>("clone cancelado.");
        if (!run.IsSuccess)
            return OperationResults.Fail<string>(run.ErrorCode, run.Message!);
        string summary = GitError.Summarize(string.Join('\n', errors));
        return OperationResults.Fail<string>(OperationErrorCode.ProcessNonZeroExit,
            GitFailures.Redact(summary.Length > 0 ? summary : "git clone falhou."), run.Value);
    }

    internal static OperationProgress? ParseProgress(string line)
    {
        Match match = ProgressLine().Match(line);
        return match.Success
            ? new OperationProgress(match.Groups["stage"].Value,
                Math.Min(100, int.Parse(match.Groups["percent"].Value, CultureInfo.InvariantCulture)))
            : null;
    }

    /// <summary>
    /// Apaga o que um clone interrompido deixou. Só é chamado para um destino que não existia ou estava vazio.
    /// </summary>
    private static async Task RemovePartialAsync(string destination, bool keepFolder)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (!Directory.Exists(destination))
                    return;
                // Os objetos do git são somente leitura; junções não são seguidas.
                foreach (string file in Directory.EnumerateFiles(destination, "*", new EnumerationOptions
                { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }

                Directory.Delete(destination, recursive: true);
                if (keepFolder)
                    Directory.CreateDirectory(destination);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // O processo encerrado pode segurar arquivos por um instante.
                await Task.Delay(200).ConfigureAwait(false);
            }
        }

        WinProvision.Core.Diagnostics.AppLog.Warn($"Sobraram arquivos de um clone interrompido em {destination}.");
    }
}
