using System.Runtime.InteropServices;
using System.Text.Json;
using WinProvision.Contracts.Operations;

namespace WinProvision.Core.Tools;

/// <summary>
/// A verified external tool, ready to be invoked out-of-process.
/// </summary>
public sealed record ToolLocation(string Name, string Version, string ExecutablePath, string Sha256);

/// <summary>
/// Resolves tools from <c>Tools/&lt;name&gt;/tool.json</c>: locates the binary for the current runtime id
/// (<c>win-x64</c> / <c>win-arm64</c>) and refuses to return it unless its SHA-256 matches the manifest.
/// </summary>
public sealed class ToolRegistry : IToolLocator
{
    private const string ManifestFileName = "tool.json";
    private const int MaxToolNameLength = 64;

    private readonly string _toolsRoot;
    private readonly string _runtimeId;
    private readonly IReadOnlyDictionary<string, string>? _pins;

    /// <param name="pins">Hashes esperados por <c>nome/rid</c>. Com pins, ferramenta fora da lista é recusada.</param>
    public ToolRegistry(string toolsRoot, string? runtimeId = null, IReadOnlyDictionary<string, string>? pins = null)
    {
        _pins = pins;
        ArgumentException.ThrowIfNullOrWhiteSpace(toolsRoot);
        _toolsRoot = Path.GetFullPath(toolsRoot);
        _runtimeId = runtimeId ?? DetectRuntimeId();
    }

    public string RuntimeId => _runtimeId;

    public static string DetectRuntimeId() => RuntimeInformation.ProcessArchitecture switch
    {
        Architecture.X64 => "win-x64",
        Architecture.Arm64 => "win-arm64",
        _ => "unsupported"
    };

    public async Task<OperationResult<ToolLocation>> ResolveAsync(string toolName, CancellationToken cancellationToken = default)
    {
        if (!IsValidToolName(toolName))
            return OperationResults.Fail<ToolLocation>(OperationErrorCode.InvalidArgument, $"Nome de ferramenta inválido: '{toolName}'.");

        if (_runtimeId == "unsupported")
            return OperationResults.Fail<ToolLocation>(OperationErrorCode.ProviderUnavailable, "Arquitetura não suportada.");

        var toolDirectory = Path.Combine(_toolsRoot, toolName);
        var manifestPath = Path.Combine(toolDirectory, ManifestFileName);
        if (!File.Exists(manifestPath))
            return OperationResults.Fail<ToolLocation>(OperationErrorCode.ProviderUnavailable, $"tool.json ausente para '{toolName}'.");

        ToolManifest? manifest;
        try
        {
            var json = await File.ReadAllTextAsync(manifestPath, cancellationToken).ConfigureAwait(false);
            manifest = JsonSerializer.Deserialize(json, ToolJsonContext.Default.ToolManifest);
        }
        catch (JsonException ex)
        {
            return OperationResults.Fail<ToolLocation>(OperationErrorCode.InvalidArgument, $"tool.json malformado em '{toolName}': {ex.Message}");
        }

        if (manifest is null)
            return OperationResults.Fail<ToolLocation>(OperationErrorCode.InvalidArgument, $"tool.json vazio em '{toolName}'.");

        if (manifest.Binaries is null || !manifest.Binaries.TryGetValue(_runtimeId, out var relativePath) || string.IsNullOrWhiteSpace(relativePath))
            return OperationResults.Fail<ToolLocation>(OperationErrorCode.ProviderUnavailable, $"'{toolName}' não possui binário para {_runtimeId}.");

        string executablePath;
        try
        {
            var fullToolDirectory = Path.GetFullPath(toolDirectory) + Path.DirectorySeparatorChar;
            executablePath = Path.GetFullPath(Path.Combine(toolDirectory, relativePath));
            if (!executablePath.StartsWith(fullToolDirectory, StringComparison.OrdinalIgnoreCase))
                return OperationResults.Fail<ToolLocation>(OperationErrorCode.InvalidArgument, $"Caminho de binário de '{toolName}' sai da pasta da ferramenta.");
        }
        catch (ArgumentException ex)
        {
            return OperationResults.Fail<ToolLocation>(OperationErrorCode.InvalidArgument, $"Caminho inválido em '{toolName}': {ex.Message}");
        }

        if (!File.Exists(executablePath))
            return OperationResults.Fail<ToolLocation>(OperationErrorCode.ProviderUnavailable, $"Binário ausente: {relativePath}");

        if (manifest.Sha256 is null || !manifest.Sha256.TryGetValue(_runtimeId, out var expectedHash) || !FileHashing.IsSha256Hex(expectedHash))
            return OperationResults.Fail<ToolLocation>(OperationErrorCode.InvalidArgument, $"SHA-256 não declarado para {_runtimeId} em '{toolName}'. Execute scripts/Sync-Tools.ps1.");

        if (_pins is not null
            && (!_pins.TryGetValue($"{toolName}/{_runtimeId}", out var pinned) || !string.Equals(pinned, expectedHash, StringComparison.OrdinalIgnoreCase)))
            return OperationResults.Fail<ToolLocation>(OperationErrorCode.HashMismatch, $"O SHA-256 declarado de '{toolName}' não é o fixado neste executável.");

        var actualHash = await FileHashing.Sha256FileAsync(executablePath, cancellationToken).ConfigureAwait(false);
        if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            return OperationResults.Fail<ToolLocation>(OperationErrorCode.HashMismatch, $"SHA-256 divergente para '{toolName}'. Esperado {expectedHash}, obtido {actualHash}.");

        return OperationResults.Ok(new ToolLocation(
            toolName,
            manifest.Version ?? "unknown",
            executablePath,
            expectedHash.ToLowerInvariant()));
    }

    /// <summary>
    /// Tool names are single folder names: letters, digits, '-', '_' and '.', no leading dot, no traversal.
    /// </summary>
    public static bool IsValidToolName(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > MaxToolNameLength || name[0] == '.')
            return false;

        return name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')
            && !name.Contains("..", StringComparison.Ordinal);
    }
}
