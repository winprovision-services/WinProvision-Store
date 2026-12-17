using WinProvision.Contracts.Operations;

namespace WinProvision.Gui.Shared.Models;

/// <summary>Resultado de uma operação sobre uma linha (instalar, atualizar ou desinstalar), na ordem de execução.</summary>
public sealed record PackageOperationOutcome(PackageRow Package, OperationResult Result);
