using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security.Cryptography;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Security;

namespace WinProvision.Core.Security;

/// <summary>
/// Cifração DPAPI (<c>CryptProtectData</c> / <c>CryptUnprotectData</c>) no escopo do usuário atual, via CsWin32 (AOT-safe).
/// O dado só é decifrável pelo mesmo usuário nesta máquina. Uma entropia fixa vincula o blob a este aplicativo.
/// </summary>
public sealed class DpapiDataProtector : IDataProtector
{
    private static readonly byte[] Entropy = "WinProvision.Next/SecureSettings/v1"u8.ToArray();

    public OperationResult<byte[]> Protect(byte[] plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        return Transform(plaintext, protect: true);
    }

    public OperationResult<byte[]> Unprotect(byte[] ciphertext)
    {
        ArgumentNullException.ThrowIfNull(ciphertext);
        if (ciphertext.Length == 0)
            return OperationResults.Fail<byte[]>(OperationErrorCode.InvalidArgument, "Blob DPAPI vazio.");

        return Transform(ciphertext, protect: false);
    }

    private static unsafe OperationResult<byte[]> Transform(byte[] input, bool protect)
    {
        fixed (byte* inputPtr = input)
        fixed (byte* entropyPtr = Entropy)
        {
            var inputBlob = new CRYPT_INTEGER_BLOB { cbData = (uint)input.Length, pbData = inputPtr };
            var entropyBlob = new CRYPT_INTEGER_BLOB { cbData = (uint)Entropy.Length, pbData = entropyPtr };
            var outputBlob = new CRYPT_INTEGER_BLOB();

            // CsWin32 gera as assinaturas com ponteiros; o blob de saída é preenchido pela API e liberado abaixo.
            bool ok = protect
                ? PInvoke.CryptProtectData(&inputBlob, null, &entropyBlob, null, null, 0, &outputBlob)
                : PInvoke.CryptUnprotectData(&inputBlob, null, &entropyBlob, null, null, 0, &outputBlob);

            if (!ok)
            {
                var code = Marshal.GetLastPInvokeError();
                return OperationResults.Fail<byte[]>(OperationErrorCode.Unknown,
                    $"{(protect ? "Cifração" : "Decifragem")} DPAPI falhou (Win32 {code}).", code);
            }

            try
            {
                var output = new byte[outputBlob.cbData];
                if (output.Length > 0)
                    new ReadOnlySpan<byte>(outputBlob.pbData, output.Length).CopyTo(output);
                return OperationResults.Ok(output);
            }
            finally
            {
                if (outputBlob.pbData is not null)
                    PInvoke.LocalFree(new HLOCAL((nint)outputBlob.pbData));
            }
        }
    }
}
