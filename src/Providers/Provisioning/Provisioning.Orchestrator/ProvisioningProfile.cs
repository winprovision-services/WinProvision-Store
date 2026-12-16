using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Contracts.Operations;

namespace WinProvision.Providers.Provisioning.Orchestrator;

/// <summary>
/// The <c>ProvisioningProfile</c> JSON document. Scopes are strings (<c>Machine</c>/<c>User</c>, <c>Provisioned</c>/<c>CurrentUser</c>)
/// so the document reads naturally and needs no reflection-based enum converter (NativeAOT).
/// </summary>
public sealed record ProvisioningProfile(
    int SchemaVersion,
    List<ProfileTweak>? Tweaks = null,
    ProfileAppxCleanup? AppxCleanup = null,
    ProfileOffice? Office = null,
    List<ProfilePackage>? Packages = null,
    string? Name = null)
{
    public const int CurrentSchemaVersion = 1;

    [JsonIgnore]
    public bool IsEmpty =>
        (Tweaks is null || Tweaks.Count == 0)
        && (AppxCleanup is null || AppxCleanup.Packages.Count == 0)
        && Office is null
        && (Packages is null || Packages.Count == 0);
}

/// <summary>
/// A package the profile installs. <c>Provider</c> is <c>winget</c>, <c>choco</c> or <c>msstore</c>. <c>Scope</c> is
/// <c>Machine</c>, <c>User</c> or <c>Default</c> (also when omitted). <c>msstore</c> always runs in the user context.
/// </summary>
public sealed record ProfilePackage(
    string Provider,
    string Id,
    string? Version = null,
    string? Scope = null,
    string? CustomArguments = null);

public sealed record ProfileTweak(string Id, string Scope, string SubKey, string ValueName, int Value);

public sealed record ProfileAppxCleanup(string Scope, List<string> Packages);

public sealed record ProfileOffice(
    string ProductId,
    string OdtUrl,
    string OdtSha256,
    List<string>? Languages = null,
    List<string>? ExcludedApps = null,
    string? Channel = null);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ProvisioningProfile))]
internal sealed partial class ProvisioningJsonContext : JsonSerializerContext
{
}

/// <summary>Reads and writes profiles with the source-generated context and validates their structure.</summary>
public static class ProvisioningProfileCodec
{
    public static OperationResult<ProvisioningProfile> Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return OperationResults.Fail<ProvisioningProfile>(OperationErrorCode.InvalidArgument, "Perfil vazio.");

        ProvisioningProfile? profile;
        try
        {
            profile = JsonSerializer.Deserialize(json, ProvisioningJsonContext.Default.ProvisioningProfile);
        }
        catch (JsonException ex)
        {
            return OperationResults.Fail<ProvisioningProfile>(OperationErrorCode.InvalidArgument, $"JSON inválido: {ex.Message}");
        }

        if (profile is null)
            return OperationResults.Fail<ProvisioningProfile>(OperationErrorCode.InvalidArgument, "Perfil vazio.");

        var validation = Validate(profile);
        return validation.IsSuccess
            ? OperationResults.Ok(profile)
            : OperationResults.Fail<ProvisioningProfile>(validation.ErrorCode, validation.Message ?? "Perfil inválido.");
    }

    public static string Serialize(ProvisioningProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return JsonSerializer.Serialize(profile, ProvisioningJsonContext.Default.ProvisioningProfile);
    }

    private static readonly string[] IntegrityBypassArguments = ["--ignore-security-hash", "--ignore-checksums"];

    public static OperationResult Validate(ProvisioningProfile profile)
    {
        if (profile.SchemaVersion != ProvisioningProfile.CurrentSchemaVersion)
            return OperationResult.Fail(OperationErrorCode.InvalidArgument,
                $"schemaVersion deve ser {ProvisioningProfile.CurrentSchemaVersion}.");

        foreach (var tweak in profile.Tweaks ?? [])
        {
            if (ProvisioningRouting.ParseTweakScope(tweak.Scope) is null)
                return OperationResult.Fail(OperationErrorCode.InvalidArgument,
                    $"Escopo de tweak inválido em '{tweak.Id}': use Machine ou User.");
        }

        if (profile.AppxCleanup is { } appx && ProvisioningRouting.ParseAppxScope(appx.Scope) is null)
            return OperationResult.Fail(OperationErrorCode.InvalidArgument,
                "Escopo de AppxCleanup inválido: use Provisioned ou CurrentUser.");

        foreach (var package in profile.Packages ?? [])
        {
            if (!ProvisioningRouting.IsKnownProfileProvider(package.Provider))
                return OperationResult.Fail(OperationErrorCode.InvalidArgument,
                    $"Provedor de pacote inválido em '{package.Id}': use winget, choco ou msstore.");

            if (string.IsNullOrWhiteSpace(package.Id))
                return OperationResult.Fail(OperationErrorCode.InvalidArgument,
                    "Pacote sem identificador no perfil.");

            // Perfis rodam sem ninguém olhando, inclusive como SYSTEM: não podem desligar a conferência de hash.
            if (package.CustomArguments is { } custom
                && IntegrityBypassArguments.Any(flag => custom.Contains(flag, StringComparison.OrdinalIgnoreCase)))
                return OperationResult.Fail(OperationErrorCode.InvalidArgument,
                    $"O pacote '{package.Id}' tenta desativar a verificação de integridade, o que não é permitido em perfis.");
            if (ProvisioningRouting.ParsePackageScope(package.Scope) is null)
                return OperationResult.Fail(OperationErrorCode.InvalidArgument,
                    $"Escopo de pacote inválido em '{package.Id}': use Machine, User ou Default.");
        }

        return OperationResult.Ok();
    }
}
