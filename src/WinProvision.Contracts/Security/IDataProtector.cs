using WinProvision.Contracts.Operations;

namespace WinProvision.Contracts.Security;

/// <summary>Cifração reversível de bytes ligada ao contexto do sistema (ex.: DPAPI do usuário atual).</summary>
public interface IDataProtector
{
    OperationResult<byte[]> Protect(byte[] plaintext);

    OperationResult<byte[]> Unprotect(byte[] ciphertext);
}
