// Explicações de falha portadas de UniGetUI.PackageEngine.Operations.PackageOperation — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-78).
using WinProvision.Contracts.Operations;
using WinProvision.Core.WindowsApi;

namespace WinProvision.Orchestration;

/// <summary>Troca a mensagem genérica de uma falha por uma que diz o que fazer.</summary>
public static class OperationDiagnostics
{
    // Códigos APPINSTALLER_CLI_ERROR_* do winget (returnCodes.md).
    private const int HashMismatch = unchecked((int)0x8A150011);
    private const int UpdateNotApplicable = unchecked((int)0x8A15002B);
    private const int InstallTechnologyMismatch = unchecked((int)0x8A15008E);
    private const int PackageInUse = unchecked((int)0x8A150101);
    private const int FileInUse = unchecked((int)0x8A150103);
    private const int PackageInUseByApplication = unchecked((int)0x8A150111);

    internal static async Task<OperationResult> ExplainAsync(MultiProviderOrchestrator orchestrator, OperationRun run, OperationResult result)
    {
        var name = run.Description.Name;
        var inUse = result.NativeExitCode is PackageInUse or FileInUse or PackageInUseByApplication
            || run.Output.Any(line => line.Contains("0x80073D02", StringComparison.OrdinalIgnoreCase));

        var message = result.NativeExitCode switch
        {
            _ when inUse => $"{name} está em uso. Feche o programa e tente novamente.",
            HashMismatch => $"O instalador de {name} não confere com o hash do manifesto, que provavelmente está desatualizado.",
            InstallTechnologyMismatch => $"A versão nova de {name} usa outro tipo de instalador. Ative \"Desinstalar antes de atualizar\" nas opções de instalação e atualize de novo.",
            UpdateNotApplicable => $"{name} pode já estar atualizado, ou nenhum instalador serve neste computador.",
            _ => result.Message,
        };

        // Só procura quem segura arquivos quando a falha pode ser isso.
        // Falha já explicada pelo código do winget não é trocada por "está em uso".
        var explained = result.NativeExitCode is HashMismatch or InstallTechnologyMismatch or UpdateNotApplicable;
        if (inUse || !explained && result.ErrorCode is OperationErrorCode.ProcessNonZeroExit or OperationErrorCode.Unknown)
        {
            try
            {
                var folder = await orchestrator.GetInstallLocationAsync(run.Identity, name, run.Description.VersionBefore ?? "").ConfigureAwait(false);
                var blockers = await LockingProcessFinder.FindInFolderAsync(folder, run.Token).ConfigureAwait(false);
                run.LockingProcesses = [.. blockers.Where(process => process.CanBeClosed)];
                // Sem arquivo bloqueado detectado, procura o próprio app aberto pelo nome, como o UniGetUI.
                if (run.LockingProcesses.Count == 0 && inUse)
                    run.LockingProcesses = RunningByName(name, run.Identity.PackageId);
                if (run.LockingProcesses.Count > 0)
                {
                    var names = string.Join(", ", run.LockingProcesses.Select(process => process.DisplayName).Distinct().Take(4));
                    message = $"{name} está em uso por: {names}. Feche e tente novamente.";
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // O diagnóstico é um extra: a falha original continua valendo.
            }
        }

        return result with { Message = message };
    }

    private static List<LockingProcess> RunningByName(string name, string packageId)
    {
        var candidates = new[] { name, packageId[(packageId.LastIndexOf('.') + 1)..] }
            .Where(candidate => candidate.Length > 0 && candidate.IndexOfAny([' ', '\\', '/', ':']) < 0)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        var found = new List<LockingProcess>();
        foreach (var candidate in candidates)
        {
            foreach (var process in System.Diagnostics.Process.GetProcessesByName(candidate))
            {
                using (process)
                {
                    if (process.Id == Environment.ProcessId)
                        continue;
                    var kind = process.MainWindowHandle != 0 ? LockingProcessKind.Window : LockingProcessKind.Console;
                    found.Add(new LockingProcess(process.Id, process.ProcessName, kind));
                }
            }
        }

        return found;
    }

    public static bool IsHashMismatch(OperationResult result) =>
        result.ErrorCode == OperationErrorCode.HashMismatch || result.NativeExitCode == HashMismatch;
}
