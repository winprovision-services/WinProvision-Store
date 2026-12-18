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
    string Channel = "Current",
    string Architecture = "64",
    bool RemoveMsi = false,
    bool UpdatesEnabled = true);

/// <summary>A product offered by default, with the update channel ODT expects for it.</summary>
public sealed record OfficeProductPreset(string ProductId, string DisplayName, string DefaultChannel);

/// <summary>
/// Official ODT product IDs, application IDs and languages offered by the front ends. Other product IDs are still accepted.
/// </summary>
public static class OfficeCatalog
{
    public static IReadOnlyList<OfficeProductPreset> Products { get; } =
    [
        new("O365ProPlusRetail", "Microsoft 365 Apps para empresas", "Current"),
        new("ProPlus2024Volume", "Office LTSC Professional Plus 2024", "PerpetualVL2024"),
        new("ProPlus2021Volume", "Office LTSC Professional Plus 2021", "PerpetualVL2021"),
        new("HomeBusiness2024Retail", "Office Home & Business 2024", "Current"),
        new("VisioPro2024Volume", "Visio LTSC Professional 2024", "PerpetualVL2024"),
        new("ProjectPro2024Volume", "Project Professional 2024", "PerpetualVL2024"),
    ];

    public static IReadOnlyList<string> Apps { get; } =
        ["Word", "Excel", "PowerPoint", "Outlook", "OneNote", "Access", "Publisher", "Teams", "OneDrive"];

    public static IReadOnlyList<string> Languages { get; } = ["pt-br", "en-us", "MatchOS"];

    public static string DefaultChannel(string productId) =>
        Products.FirstOrDefault(p => string.Equals(p.ProductId, productId, StringComparison.OrdinalIgnoreCase))?.DefaultChannel
        ?? "Current";

    /// <summary>Returns the catalog spelling of <paramref name="value"/>, or the value itself when it is not listed.</summary>
    public static string Canonical(IReadOnlyList<string> known, string value) =>
        known.FirstOrDefault(k => string.Equals(k, value, StringComparison.OrdinalIgnoreCase)) ?? value;
}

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
    /// <param name="sourcePath">Folder of the offline cache (<c>Add/@SourcePath</c>). Null uses the ODT default.</param>
    public static OperationResult<string> Build(OfficeDeploymentPlan plan, string? sourcePath = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!IsToken(plan.ProductId))
            return Invalid($"ProductId inválido: '{plan.ProductId}'.");
        if (!IsToken(plan.Channel))
            return Invalid($"Canal inválido: '{plan.Channel}'.");
        if (plan.Architecture is not ("64" or "32"))
            return Invalid($"Arquitetura inválida: '{plan.Architecture}'. Use 64 ou 32.");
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
            product.Add(new XElement("Language", new XAttribute("ID", OfficeCatalog.Canonical(OfficeCatalog.Languages, language))));
        foreach (var app in plan.ExcludedApps)
            product.Add(new XElement("ExcludeApp", new XAttribute("ID", OfficeCatalog.Canonical(OfficeCatalog.Apps, app))));

        var add = new XElement("Add",
            new XAttribute("OfficeClientEdition", plan.Architecture),
            new XAttribute("Channel", plan.Channel),
            product);
        if (sourcePath is not null)
            add.SetAttributeValue("SourcePath", sourcePath);

        var configuration = new XElement("Configuration",
            add,
            new XElement("Updates", new XAttribute("Enabled", plan.UpdatesEnabled ? "TRUE" : "FALSE")),
            plan.RemoveMsi ? new XElement("RemoveMSI") : null,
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
/// Runs Office silently through ODT: downloads the verified ODT, extracts it, and runs <c>setup.exe /configure</c>
/// (install) or <c>setup.exe /download</c> (offline cache). The ODT and its configuration live in a fresh temp directory that
/// is removed in all cases; only the cache requested by <see cref="DownloadAsync"/> stays on disk.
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

    public Task<OperationResult> InstallAsync(
        OfficeDeploymentToolSource tool,
        OfficeDeploymentPlan plan,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        RunAsync(tool, plan, cacheDirectory: null, progress, cancellationToken);

    /// <summary>Downloads the Office installation files into <paramref name="outputDirectory"/> without installing.</summary>
    public async Task<OperationResult> DownloadAsync(
        OfficeDeploymentToolSource tool,
        OfficeDeploymentPlan plan,
        string outputDirectory,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(outputDirectory) || !Path.IsPathFullyQualified(outputDirectory))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "A pasta de saída deve ser um caminho absoluto.");

        return await RunAsync(tool, plan, outputDirectory, progress, cancellationToken).ConfigureAwait(false);
    }

    private async Task<OperationResult> RunAsync(
        OfficeDeploymentToolSource tool,
        OfficeDeploymentPlan plan,
        string? cacheDirectory,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(plan);

        if (tool.Url is null || !tool.Url.IsAbsoluteUri || tool.Url.Scheme != Uri.UriSchemeHttps)
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "O ODT deve ser baixado por HTTPS.");
        if (!IsSha256(tool.Sha256))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "SHA-256 do ODT ausente ou inválido.");

        var config = OfficeConfigurationBuilder.Build(plan, cacheDirectory);
        if (!config.IsSuccess || config.Value is null)
            return OperationResult.Fail(config.ErrorCode, config.Message ?? "Configuração do Office inválida.");

        var workDir = Path.Combine(_workRoot, "WinProvision-ODT-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(workDir);
            if (cacheDirectory is not null)
            {
                try
                {
                    Directory.CreateDirectory(cacheDirectory);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return OperationResult.Fail(OperationErrorCode.Unknown, $"Não foi possível criar a pasta '{cacheDirectory}': {ex.Message}");
                }
            }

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

            var downloading = cacheDirectory is not null;
            progress?.Report(downloading
                ? new OperationProgress("office-cache", Message: "Baixando os arquivos do Office.")
                : new OperationProgress("office-install", Message: "Instalando o Office (silencioso)."));
            var setup = await RunElevatedAsync(
                    Path.Combine(extractDir, "setup.exe"), [downloading ? "/download" : "/configure", configPath], InstallTimeout, cancellationToken)
                .ConfigureAwait(false);
            if (setup.Value is null)
                return OperationResult.Fail(setup.ErrorCode, setup.Message ?? "Elevação exigida.");
            if (setup.Value.TimedOut || setup.Value.ExitCode != 0)
                return Native(setup.Value, downloading
                    ? "O ODT retornou erro durante o download do Office."
                    : "O ODT retornou erro durante a instalação do Office.");

            return OperationResult.Ok(downloading ? $"Arquivos do Office baixados em '{cacheDirectory}'." : "Office instalado.");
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

