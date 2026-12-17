// Resolução, saneamento e comandos pré/pós portados de UniGetUI (InstallOptionsFactory e PackageOperation) e
// divisão de argumentos de WinGetPkgOperationHelper — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
using System.Diagnostics;
using System.Text;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Settings;
using WinProvision.Core.Process;

namespace WinProvision.Platform.InstallOptions;

using Options = WinProvision.Contracts.Packages.InstallOptions;

/// <param name="store">Opções salvas por pacote e gerenciador.</param>
/// <param name="processes">Executa os comandos pré/pós.</param>
/// <param name="policy">O que o usuário liberou; consultado a cada operação.</param>
public sealed class InstallOptionsPipeline(
    IInstallOptionsStore store,
    IProcessRunner processes,
    Func<CancellationToken, Task<InstallOptionsSettings>> policy) : IInstallOptionsPipeline
{
    private const string Stage = "install-options";

    public static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(10);

    public async Task<InstallRequest> ResolveAsync(InstallRequest request, PackageOperationKind kind, string packageName,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = await policy(cancellationToken).ConfigureAwait(false);
        var options = Secure(request.Options ?? store.Load(request.Identity.ProviderId, request.Identity.PackageId), allowed);
        var update = kind == PackageOperationKind.Update;

        // O que o pedido diz explicitamente vence a opção salva. A versão salva não fixa atualizações.
        return request with
        {
            Version = request.Version ?? (update ? null : options.Version),
            Scope = request.Scope != PackageScope.Default ? request.Scope : options.Scope,
            Silent = request.Silent && options.Silent,
            Force = request.Force || options.Force,
            CustomArguments = request.CustomArguments ?? options.CustomArguments,
            RunElevated = request.RunElevated || options.RunElevated,
            SkipHashCheck = request.SkipHashCheck || options.SkipHashCheck,
            PreRelease = request.PreRelease || options.PreRelease,
            Architecture = request.Architecture ?? options.Architecture,
            InstallLocation = ExpandLocation(options.InstallLocation, request.Identity.PackageId, packageName, allowed.ExpandEnvVarsWithPercentSyntax),
            ExtraArguments = [.. request.ExtraArguments, .. SplitArguments(update ? options.UpdateParameters : options.InstallParameters)],
            Options = options,
        };
    }

    public async Task<UninstallRequest> ResolveAsync(UninstallRequest request, string packageName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = await policy(cancellationToken).ConfigureAwait(false);
        var options = Secure(request.Options ?? store.Load(request.Identity.ProviderId, request.Identity.PackageId), allowed);
        return request with
        {
            Scope = request.Scope != PackageScope.Default ? request.Scope : options.Scope,
            Silent = request.Silent && options.Silent,
            RunElevated = request.RunElevated || options.RunElevated,
            RemoveData = request.RemoveData || options.RemoveData,
            ExtraArguments = [.. request.ExtraArguments, .. SplitArguments(options.UninstallParameters)],
            Options = options,
        };
    }

    public async Task<OperationResult> RunBeforeAsync(Options options, PackageOperationKind kind,
        IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!string.IsNullOrWhiteSpace(options.KillBeforeOperation))
        {
            var allowed = await policy(cancellationToken).ConfigureAwait(false);
            var survivors = await CloseAsync(options.KillBeforeOperation, allowed.ForceKillProcesses, progress, cancellationToken).ConfigureAwait(false);
            // Como no UniGetUI: processo que não fechou e que o usuário não liberou matar impede a operação.
            if (survivors.Count > 0)
                return OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit,
                    $"Os processos {string.Join(", ", survivors)} não fecharam e não serão encerrados à força. Ative \"Tentar encerrar os processos que se recusam a fechar\" em Operações de pacotes.");
        }

        var (command, abort) = kind switch
        {
            PackageOperationKind.Update => (options.PreUpdateCommand, options.AbortOnPreUpdateFail),
            PackageOperationKind.Uninstall => (options.PreUninstallCommand, options.AbortOnPreUninstallFail),
            _ => (options.PreInstallCommand, options.AbortOnPreInstallFail),
        };
        var result = await RunAsync(command, progress, cancellationToken).ConfigureAwait(false);
        return result.IsSuccess || !abort ? OperationResult.Ok() : result;
    }

    public async Task RunAfterAsync(Options options, PackageOperationKind kind,
        IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var command = kind switch
        {
            PackageOperationKind.Update => options.PostUpdateCommand,
            PackageOperationKind.Uninstall => options.PostUninstallCommand,
            _ => options.PostInstallCommand,
        };
        await RunAsync(command, progress, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Descarta o que a política não libera e limpa operadores de shell dos argumentos.</summary>
    public static Options Secure(Options options, InstallOptionsSettings allowed)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(allowed);
        var args = allowed.AllowCustomArguments;
        var percent = allowed.ExpandEnvVarsWithPercentSyntax;
        var commands = allowed.AllowPrePostCommands;
        return options with
        {
            InstallParameters = args ? Sanitize(options.InstallParameters, percent) : null,
            UpdateParameters = args ? Sanitize(options.UpdateParameters, percent) : null,
            UninstallParameters = args ? Sanitize(options.UninstallParameters, percent) : null,
            PreInstallCommand = commands ? options.PreInstallCommand : null,
            PostInstallCommand = commands ? options.PostInstallCommand : null,
            PreUpdateCommand = commands ? options.PreUpdateCommand : null,
            PostUpdateCommand = commands ? options.PostUpdateCommand : null,
            PreUninstallCommand = commands ? options.PreUninstallCommand : null,
            PostUninstallCommand = commands ? options.PostUninstallCommand : null,
        };
    }

    private static string? Sanitize(string? value, bool percentSyntax)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        // Expande antes de limpar: o resultado da variável também passa pelo filtro de operadores de shell.
        var expanded = EnvironmentVariableExpander.Expand(value, percentSyntax);
        return new string([.. expanded.Where(c => c is not ('&' or '|' or ';' or '<' or '>' or '\r' or '\n'))]);
    }

    /// <summary>Expande <c>%PACKAGE%</c>, <c>%NAME%</c> e variáveis de ambiente na pasta de instalação.</summary>
    public static string? ExpandLocation(string? location, string packageId, string packageName, bool percentSyntax = false)
    {
        if (string.IsNullOrWhiteSpace(location))
            return null;

        static string Legal(string value) =>
            string.Concat(value.Split(Path.GetInvalidFileNameChars())).Replace("%", "", StringComparison.Ordinal).Trim(' ', '.');

        var id = Legal(packageId);
        var name = Legal(packageName) is { Length: > 0 } legal ? legal : id;
        return EnvironmentVariableExpander.Expand(location.Trim().Replace('/', '\\')
            .Replace("%PACKAGE%", id, StringComparison.OrdinalIgnoreCase)
            .Replace("%NAME%", name, StringComparison.OrdinalIgnoreCase), percentSyntax);
    }

    /// <summary>Divide como o Windows divide uma linha de comando (aspas e barras invertidas).</summary>
    public static IReadOnlyList<string> SplitArguments(string? commandLine)
    {
        List<string> arguments = [];
        if (commandLine is null)
            return arguments;

        var current = new StringBuilder();
        var inQuotes = false;
        var hasArgument = false;
        for (var i = 0; i < commandLine.Length; i++)
        {
            var c = commandLine[i];
            if (c == '\\')
            {
                var backslashes = 0;
                while (i < commandLine.Length && commandLine[i] == '\\')
                {
                    backslashes++;
                    i++;
                }

                if (i < commandLine.Length && commandLine[i] == '"')
                {
                    current.Append('\\', backslashes / 2);
                    if (backslashes % 2 == 1)
                        current.Append('"');
                    else
                        inQuotes = !inQuotes;
                }
                else
                {
                    current.Append('\\', backslashes);
                    i--;
                }

                hasArgument = true;
            }
            else if (c == '"')
            {
                if (inQuotes && i + 1 < commandLine.Length && commandLine[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }

                hasArgument = true;
            }
            else if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (hasArgument)
                    arguments.Add(current.ToString());
                current.Clear();
                hasArgument = false;
            }
            else
            {
                current.Append(c);
                hasArgument = true;
            }
        }

        if (hasArgument)
            arguments.Add(current.ToString());
        return arguments;
    }

    /// <summary>Fecha os processos pedidos; devolve os que continuam vivos (só acontece quando <paramref name="force"/> é falso ou o encerramento falha).</summary>
    private static async Task<IReadOnlyList<string>> CloseAsync(string names, bool force, IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        List<string> survivors = [];
        foreach (var name in names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var process = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
            foreach (var running in Process.GetProcessesByName(process))
            {
                using (running)
                {
                    try
                    {
                        progress?.Report(new OperationProgress(Stage, Message: $"Encerrando {running.ProcessName}..."));
                        // Pede para fechar; só encerra à força se o usuário liberou.
                        if (running.CloseMainWindow())
                        {
                            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                            limit.CancelAfter(TimeSpan.FromSeconds(5));
                            try
                            {
                                await running.WaitForExitAsync(limit.Token).ConfigureAwait(false);
                            }
                            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                            {
                            }
                        }

                        if (force && !running.HasExited)
                        {
                            running.Kill(entireProcessTree: true);
                            await running.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
                        }

                        if (!running.HasExited)
                            survivors.Add(process);
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                    {
                        progress?.Report(new OperationProgress(Stage, Message: $"Não foi possível encerrar {process}: {ex.Message}"));
                        survivors.Add(process);
                    }
                }
            }
        }

        return [.. survivors.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private async Task<OperationResult> RunAsync(string? command, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command))
            return OperationResult.Ok();

        progress?.Report(new OperationProgress(Stage, Message: $"Executando: {command}"));
        void Forward(string line) => progress?.Report(new OperationProgress(Stage, Message: line));
        var run = await processes.RunAsync(new ProcessRunOptions(
            Path.Combine(Environment.SystemDirectory, "cmd.exe"), ["/C", command],
            Timeout: CommandTimeout, OnStandardOutput: Forward, OnStandardError: Forward), cancellationToken).ConfigureAwait(false);

        return run.ExitCode == 0 && !run.TimedOut
            ? OperationResult.Ok()
            : OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit, $"O comando '{command}' falhou (código {run.ExitCode}).", run.ExitCode);
    }
}
