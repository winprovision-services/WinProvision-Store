using System.Xml.Linq;
using WinProvision.Contracts.Download;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Elevation;
using WinProvision.Core.Process;

namespace WinProvision.Providers.Provisioning.Office;

/// <summary>What to install. Languages and excluded apps are emitted as ODT <c>Language</c> / <c>ExcludeApp</c> entries.</summary>
public sealed record OfficeDeploymentPlan(
    string ProductId,
    IReadOnlyList<string> Languages,
    IReadOnlyList<string> ExcludedApps,
    string Channel = "Current");

/// <summary>
/// The Office Deployment Tool self-extractor. <see cref="Sha256"/> is mandatory: the executable is run with elevation,
/// so the download is verified before it is ever executed.
/// </summary>
public sealed record OfficeDeploymentToolSource(Uri Url, string Sha256);

/// <summary>
/// Builds the ODT <c>configuration.xml</c>. Validates every value against a strict character set, so the generated XML
/// cannot be steered by profile content.
/// </summary>
public static class OfficeConfigurationBuilder
{
    public static OperationResult<string> Build(OfficeDeploymentPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!IsToken(plan.ProductId))
            return Invalid($"ProductId inválido: '{plan.ProductId}'.");
        if (!IsToken(plan.Channel))
            return Invalid($"Canal inválido: '{plan.Channel}'.");
        if (plan.Languages.Count == 0)
            return Invalid("Ao menos um idioma é obrigatório.");
        foreach (var language in plan.Languages)
        {
            if (!IsLanguageTag(language))
                return Invalid($"Idioma inválido: '{language}'.");
        }
        foreach (var app in plan.ExcludedApps)
        {
            if (!IsToken(app))
                return Invalid($"Aplicativo excluído inválido: '{app}'.");
        }

        var product = new XElement("Product", new XAttribute("ID", plan.ProductId));
        foreach (var language in plan.Languages)
            product.Add(new XElement("Language", new XAttribute("ID", language)));
        foreach (var app in plan.ExcludedApps)
            product.Add(new XElement("ExcludeApp", new XAttribute("ID", app)));

        var configuration = new XElement("Configuration",
            new XElement("Add",
                new XAttribute("OfficeClientEdition", "64"),
                new XAttribute("Channel", plan.Channel),
                product),
            new XElement("Display", new XAttribute("Level", "None"), new XAttribute("AcceptEULA", "TRUE")));

        var document = new XDocument(new XDeclaration("1.0", "utf-8", null), configuration);
        return OperationResults.Ok(document.ToString(SaveOptions.None));
    }

    private static bool IsToken(string? value) =>
        !string.IsNullOrEmpty(value) && value.Length <= 64 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static bool IsLanguageTag(string? value) =>
        !string.IsNullOrEmpty(value) && value.Length <= 16 && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    private static OperationResult<string> Invalid(string message) =>
        OperationResults.Fail<string>(OperationErrorCode.InvalidArgument, message);
}

/// <summary>
/// Installs Office silently through ODT: downloads the verified ODT, extracts it, and runs <c>setup.exe /configure</c>.
/// Everything is written to a fresh temp directory that is removed in all cases, so no configuration or tool stays on disk.
/// </summary>
public sealed class OfficeInstaller(
    IDownloadService downloads,
    IProcessRunner processRunner,
    string? workRootDirectory = null,
    IElevationService? elevation = null)
{
    private static readonly TimeSpan InstallTimeout = TimeSpan.FromHours(2);
    private static readonly TimeSpan ExtractTimeout = TimeSpan.FromMinutes(5);

    private readonly IDownloadService _downloads = downloads ?? throw new ArgumentNullException(nameof(downloads));
    private readonly IProcessRunner _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
    private readonly string _workRoot = workRootDirectory ?? Path.GetTempPath();

    public async Task<OperationResult> InstallAsync(
        OfficeDeploymentToolSource tool,
        OfficeDeploymentPlan plan,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(plan);

        if (tool.Url is null || !tool.Url.IsAbsoluteUri || tool.Url.Scheme != Uri.UriSchemeHttps)
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "O ODT deve ser baixado por HTTPS.");
        if (!IsSha256(tool.Sha256))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "SHA-256 do ODT ausente ou inválido.");

        var config = OfficeConfigurationBuilder.Build(plan);
        if (!config.IsSuccess || config.Value is null)
            return OperationResult.Fail(config.ErrorCode, config.Message ?? "Configuração do Office inválida.");

        var workDir = Path.Combine(_workRoot, "WinProvision-ODT-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(workDir);
            var configPath = Path.Combine(workDir, "configuration.xml");
            var odtExe = Path.Combine(workDir, "officedeploymenttool.exe");
            var extractDir = Path.Combine(workDir, "odt");

            await File.WriteAllTextAsync(configPath, config.Value, cancellationToken).ConfigureAwait(false);

            progress?.Report(new OperationProgress("office-download", Message: "Baixando o Office Deployment Tool."));
            var download = await _downloads.DownloadAsync(
                    new DownloadRequest(tool.Url, odtExe, tool.Sha256.ToLowerInvariant()),
                    progress,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!download.IsSuccess)
                return download;

            progress?.Report(new OperationProgress("office-extract", Message: "Extraindo o ODT."));
            var extract = await RunElevatedAsync(
                    odtExe, [$"/extract:{extractDir}", "/quiet"], ExtractTimeout, cancellationToken)
                .ConfigureAwait(false);
            if (extract.Value is null)
                return OperationResult.Fail(extract.ErrorCode, extract.Message ?? "Elevação exigida.");
            if (extract.Value.TimedOut || extract.Value.ExitCode != 0)
                return Native(extract.Value, "Falha ao extrair o ODT.");

            progress?.Report(new OperationProgress("office-install", Message: "Instalando o Office (silencioso)."));
            var setup = await RunElevatedAsync(
                    Path.Combine(extractDir, "setup.exe"), ["/configure", configPath], InstallTimeout, cancellationToken)
                .ConfigureAwait(false);
            if (setup.Value is null)
                return OperationResult.Fail(setup.ErrorCode, setup.Message ?? "Elevação exigida.");
            if (setup.Value.TimedOut || setup.Value.ExitCode != 0)
                return Native(setup.Value, "O ODT retornou erro durante a instalação do Office.");

            return OperationResult.Ok("Office instalado.");
        }
        finally
        {
            TryDeleteDirectory(workDir);
        }
    }

    private async Task<OperationResult<ProcessRunResult>> RunElevatedAsync(
        string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (elevation is not null)
        {
            var prepared = await elevation.PrepareAsync(fileName, arguments, cancellationToken).ConfigureAwait(false);
            if (prepared.Value is null)
                return OperationResults.Fail<ProcessRunResult>(prepared.ErrorCode, prepared.Message ?? "Elevação exigida.");
            (fileName, arguments) = (prepared.Value.FileName, prepared.Value.Arguments);
        }

        var run = await _processRunner
            .RunAsync(new ProcessRunOptions(fileName, arguments, Timeout: timeout), cancellationToken)
            .ConfigureAwait(false);
        return OperationResults.Ok(run);
    }

    private static OperationResult Native(ProcessRunResult run, string message) =>
        run.TimedOut
            ? OperationResult.Fail(OperationErrorCode.Timeout, message)
            : OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit, $"{message} (código {run.ExitCode}).", run.ExitCode);

    private static bool IsSha256(string? value) =>
        value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (IOException)
        {
            // Best effort: the temp directory is uniquely named and lives under the system temp root.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

