using System.Security.Cryptography;
using System.Text;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Security;
using WinProvision.Core.Security;
using WinProvision.Platform.Settings;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class SecureSettingsStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wp-secure-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void DpapiRoundTripsBytesAndHidesPlaintext()
    {
        var protector = new DpapiDataProtector();
        var plain = Encoding.UTF8.GetBytes("ghp_token_de_teste_1234567890");

        var cipher = protector.Protect(plain);
        Assert.True(cipher.IsSuccess, cipher.Message);
        Assert.False(cipher.Value!.AsSpan().IndexOf(plain.AsSpan()) >= 0);

        var back = protector.Unprotect(cipher.Value!);
        Assert.True(back.IsSuccess, back.Message);
        Assert.Equal(plain, back.Value);
    }

    [Fact]
    public void DpapiRejectsTamperedCiphertext()
    {
        var protector = new DpapiDataProtector();
        var cipher = protector.Protect("segredo"u8.ToArray()).Value!;
        cipher[^1] ^= 0xFF;

        var result = protector.Unprotect(cipher);

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public void DpapiRejectsEmptyBlob()
    {
        var result = new DpapiDataProtector().Unprotect([]);

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
    }

    [Fact]
    public async Task SecretSetGetRemoveWithRealDpapi()
    {
        Directory.CreateDirectory(_root);
        var file = Path.Combine(_root, "secure.dat");
        using var store = new DpapiSecureSettingsStore(file);

        var set = await store.SetSecretAsync("github.token", "ghp_exemplo_xyz");
        var get = await store.GetSecretAsync("github.token");
        var removed = await store.RemoveSecretAsync("github.token");
        var afterRemoval = await store.GetSecretAsync("github.token");

        Assert.True(set.IsSuccess, set.Message);
        Assert.Equal("ghp_exemplo_xyz", get.Value);
        Assert.True(removed.IsSuccess);
        Assert.Null(afterRemoval.Value);
        Assert.DoesNotContain("ghp_exemplo_xyz", await File.ReadAllTextAsync(file, Encoding.Latin1));
    }

    [Fact]
    public async Task SecretStoreUsesFakeProtectorWithoutTouchingDpapi()
    {
        Directory.CreateDirectory(_root);
        using var store = new DpapiSecureSettingsStore(Path.Combine(_root, "secure.dat"), new ReversingProtector());

        await store.SetSecretAsync("a", "um");
        await store.SetSecretAsync("b", "dois");

        Assert.Equal("um", (await store.GetSecretAsync("a")).Value);
        Assert.Equal("dois", (await store.GetSecretAsync("b")).Value);
        Assert.Null((await store.GetSecretAsync("c")).Value);
    }

    [Fact]
    public async Task TamperedSecretFileFailsToRead()
    {
        Directory.CreateDirectory(_root);
        var file = Path.Combine(_root, "secure.dat");
        using var store = new DpapiSecureSettingsStore(file);
        await store.SetSecretAsync("github.token", "valor");
        var bytes = await File.ReadAllBytesAsync(file);
        bytes[bytes.Length / 2] ^= 0x5A;
        await File.WriteAllBytesAsync(file, bytes);

        var result = await store.GetSecretAsync("github.token");

        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("../escape")]
    [InlineData("com espaco")]
    public async Task InvalidSecretNamesAreRejected(string name)
    {
        using var store = new DpapiSecureSettingsStore(Path.Combine(_root, "secure.dat"), new ReversingProtector());

        var result = await store.SetSecretAsync(name, "valor");

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
        Assert.False(File.Exists(Path.Combine(_root, "secure.dat")));
    }

    /// <summary>Protetor de teste: inverte bytes. Só valida o fluxo do armazenamento, não a segurança.</summary>
    private sealed class ReversingProtector : IDataProtector
    {
        public OperationResult<byte[]> Protect(byte[] plaintext) => OperationResults.Ok(Reverse(plaintext));

        public OperationResult<byte[]> Unprotect(byte[] ciphertext) => OperationResults.Ok(Reverse(ciphertext));

        private static byte[] Reverse(byte[] data) => data.Reverse().ToArray();
    }
}
