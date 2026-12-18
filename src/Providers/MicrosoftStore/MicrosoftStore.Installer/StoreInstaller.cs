using WinProvision.Contracts.Operations;
using WinProvision.Engine.Base.Parsing;
using WinProvision.Providers.MicrosoftStore.Interop;

namespace WinProvision.Providers.MicrosoftStore.Installer;

/// <summary>
/// Microsoft Store installer specialist: <c>store install</c>, <c>store update --apply</c>, and uninstall through the
/// WinRT package API (<c>store.exe</c> has no uninstall command). It depends only on its Interop layer and shared
/// Core/Contracts. It never references Catalog, Inventory, Bootstrap or the orchestrator.
/// </summary>
public sealed class StoreInstaller
{
    public const string Stage = "store.installer";

    private readonly StoreClient _client;
    private readonly IAppxPackageRemover _remover;

    public StoreInstaller(StoreClient client, IAppxPackageRemover remover)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _remover = remover ?? throw new ArgumentNullException(nameof(remover));
    }

    /// <summary>True for the Microsoft Store app itself, whose self-update terminates <c>store.exe</c>.</summary>
    public static bool IsStoreSelf(string? target)
    {
        var value = target?.Trim();
        return string.Equals(value, StoreIdentity.StoreProductId, StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, StoreIdentity.StorePackageFamilyName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Installs a product with <c>store install &lt;productId&gt;</c>.</summary>
    public Task<OperationResult> InstallAsync(
        string productId,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var id = productId?.Trim() ?? string.Empty;
        if (!IsValidArgument(id))
            return Task.FromResult(Invalid("O identificador do produto é obrigatório e não pode começar com '-'."));

        return RunStoreVerbAsync(
            verb: "install",
            target: id,
            arguments: ["install", id],
            selfUpdate: false,
            successMessage: $"Instalação concluída: {id}.",
            progress,
            cancellationToken);
    }

    /// <summary>Updates a product with <c>store update &lt;target&gt; --apply</c>. A self-update of the Store is judged by its termination code.</summary>
    public Task<OperationResult> UpdateAsync(
        string target,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var id = target?.Trim() ?? string.Empty;
        if (!IsValidArgument(id))
            return Task.FromResult(Invalid("O alvo da atualização é obrigatório e não pode começar com '-'."));

        return RunStoreVerbAsync(
            verb: "update",
            target: id,
            arguments: ["update", id, "--apply"],
            selfUpdate: IsStoreSelf(id),
            successMessage: $"Atualização concluída: {id}.",
            progress,
            cancellationToken);
    }

    /// <summary>Removes an MSIX package for the current user, by its full name (<c>Name_Version_Arch_ResourceId_PublisherId</c>).</summary>
    public async Task<OperationResult> UninstallAsync(
        string packageFullName,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var name = packageFullName?.Trim() ?? string.Empty;
        if (!IsValidPackageFullName(name))
            return Invalid("O nome completo do pacote contém caracteres inválidos.");

        progress?.Report(new OperationProgress(Stage, Message: $"Removendo {name}..."));
        return await _remover.RemoveAsync(name, cancellationToken).ConfigureAwait(false);
    }

    private async Task<OperationResult> RunStoreVerbAsync(
        string verb,
        string target,
        IReadOnlyList<string> arguments,
        bool selfUpdate,
        string successMessage,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        progress?.Report(new OperationProgress(Stage, Message: $"store {verb} {target}..."));

        void Forward(string line)
        {
            // store.exe colore a saída com sequências ANSI; na interface elas apareceriam como "[38;5;12m".
            var text = BoxDrawingTableParser.StripAnsi(line).Trim();
            if (text.Length > 0)
                progress?.Report(new OperationProgress(Stage, Message: text));
        }

        var run = await _client.RunStoreAsync(arguments, Forward, StoreClient.InstallTimeout, cancellationToken).ConfigureAwait(false);
        if (run.Value is null)
            return OperationResult.Fail(run.ErrorCode, run.Message ?? $"Falha ao executar 'store {verb}'.", run.NativeExitCode);

        var command = run.Value;
        var lines = command.StandardOutput.Split('\n').Concat(command.StandardError.Split('\n'));
        if (StoreOperationOutput.FindFailure(lines, target) is { } failure)
            return failure;

        if (command.ExitCode == 0)
            return OperationResult.Ok(successMessage);

        // The AppX service ends store.exe itself when it registers a new Store version. With no reported error, that is the Store's success.
        if (selfUpdate && StoreOperationOutput.IsSelfUpdateTerminationCode(command.ExitCode))
            return OperationResult.Ok("Microsoft Store atualizada: o AppX encerrou store.exe ao registrar a nova versão.");

        return OperationResult.Fail(
            OperationErrorCode.ProcessNonZeroExit,
            $"'store {verb}' terminou com código {command.ExitCode}.",
            command.ExitCode);
    }

    private static bool IsValidArgument(string value) =>
        value.Length > 0 && !value.StartsWith('-');

    /// <summary>Package full names use only letters, digits and <c>. - _ ~</c>, so a value can never be read as an option or a path.</summary>
    private static bool IsValidPackageFullName(string value) =>
        IsValidArgument(value) && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or '~');

    private static OperationResult Invalid(string message) =>
        OperationResult.Fail(OperationErrorCode.InvalidArgument, message);
}

/// <summary>Removes an installed MSIX package for the current user. Replaceable for tests.</summary>
public interface IAppxPackageRemover
{
    Task<OperationResult> RemoveAsync(string packageFullName, CancellationToken cancellationToken = default);
}
