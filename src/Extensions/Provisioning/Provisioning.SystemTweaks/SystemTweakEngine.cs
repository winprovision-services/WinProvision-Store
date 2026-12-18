using Microsoft.Win32;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Storage;

namespace WinProvision.Providers.Provisioning.SystemTweaks;

/// <summary>
/// Hive selection for a tweak. <see cref="Machine"/> always targets HKLM (used in <c>SetupComplete</c> as SYSTEM);
/// <see cref="User"/> targets HKCU and must only run inside the user's own session (<c>FirstLogon</c>).
/// </summary>
public enum TweakScope
{
    Machine = 0,
    User = 1
}

/// <summary>A single idempotent DWORD policy written under a registry key.</summary>
public sealed record RegistryDWordTweak(
    string Id,
    TweakScope Scope,
    string SubKey,
    string ValueName,
    int Value);

public enum TweakAction
{
    Applied = 0,
    AlreadyApplied = 1,
    Reverted = 2
}

/// <param name="PreviousValue">Value present before the change; <c>null</c> means the value did not exist.</param>
public sealed record TweakOutcome(string Id, TweakAction Action, int? PreviousValue);

/// <summary>
/// Applies and reverts registry policies. Applying is idempotent: a tweak whose value already matches is not written again.
/// Reverting restores the previous value, or deletes the value when it did not exist before.
/// </summary>
public sealed class SystemTweakEngine(IRegistryService registry)
{
    private readonly IRegistryService _registry = registry ?? throw new ArgumentNullException(nameof(registry));

    public OperationResult<TweakOutcome> Apply(RegistryDWordTweak tweak)
    {
        if (Validate(tweak) is { } invalid)
            return invalid;

        try
        {
            var hive = ToHive(tweak.Scope);
            var previous = ReadDWord(hive, tweak);
            if (previous == tweak.Value)
                return OperationResults.Ok(new TweakOutcome(tweak.Id, TweakAction.AlreadyApplied, previous), "Já aplicado.");

            _registry.SetDWord(hive, tweak.SubKey, tweak.ValueName, tweak.Value);
            return OperationResults.Ok(new TweakOutcome(tweak.Id, TweakAction.Applied, previous));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return OperationResults.Fail<TweakOutcome>(OperationErrorCode.RegistryError, $"Falha ao aplicar '{tweak.Id}': {ex.Message}");
        }
    }

    /// <summary>Restores the value captured in <paramref name="outcome"/>. Requires the same tweak definition used to apply it.</summary>
    public OperationResult<TweakOutcome> Revert(RegistryDWordTweak tweak, TweakOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        if (Validate(tweak) is { } invalid)
            return invalid;
        if (!string.Equals(outcome.Id, tweak.Id, StringComparison.Ordinal))
            return OperationResults.Fail<TweakOutcome>(OperationErrorCode.InvalidArgument, "Resultado não corresponde ao tweak informado.");

        try
        {
            var hive = ToHive(tweak.Scope);
            if (outcome.PreviousValue is { } previous)
                _registry.SetDWord(hive, tweak.SubKey, tweak.ValueName, previous);
            else
                _registry.DeleteValue(hive, tweak.SubKey, tweak.ValueName);

            return OperationResults.Ok(new TweakOutcome(tweak.Id, TweakAction.Reverted, outcome.PreviousValue));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return OperationResults.Fail<TweakOutcome>(OperationErrorCode.RegistryError, $"Falha ao reverter '{tweak.Id}': {ex.Message}");
        }
    }

    internal static RegistryHive ToHive(TweakScope scope) => scope switch
    {
        TweakScope.Machine => RegistryHive.LocalMachine,
        TweakScope.User => RegistryHive.CurrentUser,
        _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, "Escopo de tweak desconhecido.")
    };

    private int? ReadDWord(RegistryHive hive, RegistryDWordTweak tweak)
    {
        var raw = _registry.GetString(hive, tweak.SubKey, tweak.ValueName);
        return raw is not null && int.TryParse(raw, out var value) ? value : null;
    }

    private static OperationResult<TweakOutcome>? Validate(RegistryDWordTweak tweak)
    {
        ArgumentNullException.ThrowIfNull(tweak);
        if (string.IsNullOrWhiteSpace(tweak.Id))
            return Invalid("Tweak sem identificador.");
        if (!Enum.IsDefined(tweak.Scope))
            return Invalid($"Escopo inválido em '{tweak.Id}'.");
        if (string.IsNullOrWhiteSpace(tweak.SubKey)
            || tweak.SubKey.StartsWith('\\')
            || tweak.SubKey.Contains("..", StringComparison.Ordinal)
            || tweak.SubKey.Contains(':', StringComparison.Ordinal))
            return Invalid($"Chave de registro inválida em '{tweak.Id}'. Use caminho relativo à hive.");
        if (string.IsNullOrWhiteSpace(tweak.ValueName))
            return Invalid($"Nome de valor vazio em '{tweak.Id}'.");
        return null;
    }

    private static OperationResult<TweakOutcome> Invalid(string message) =>
        OperationResults.Fail<TweakOutcome>(OperationErrorCode.InvalidArgument, message);
}
