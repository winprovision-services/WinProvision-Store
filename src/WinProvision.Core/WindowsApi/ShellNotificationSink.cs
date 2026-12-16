// EXCEÇÃO documentada a NativeMethods.txt: Shell_NotifyIconW e NOTIFYICONDATAW são declarados manualmente aqui porque
// o CsWin32 não gera essas APIs para AnyCPU (PInvoke005: NOTIFYICONDATAW depende do tamanho do ponteiro).
// Layout conforme shellapi.h (Windows 10+): 976 bytes em 64 bits (x64 e ARM64). Ver THIRD-PARTY-NOTICES.md.
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using WinProvision.Contracts.Notifications;
using WinProvision.Contracts.Operations;

namespace WinProvision.Core.WindowsApi;

/// <summary>
/// Exibe balão nativo via <c>Shell_NotifyIconW</c>: cria um ícone de bandeja com <c>NIF_INFO</c> sem janela própria,
/// aguarda <paramref name="visibleFor"/> e remove o ícone. Não há loop de mensagens nem processo residente.
/// Envios são serializados, pois o ícone usa um único identificador.
/// </summary>
public sealed partial class ShellNotificationSink(TimeSpan visibleFor) : IUserNotificationSink, IDisposable
{
    private const uint NimAdd = 0;
    private const uint NimDelete = 2;
    private const uint NifIcon = 0x2;
    private const uint NifTip = 0x4;
    private const uint NifInfo = 0x10;
    private const nint IdiApplication = 32512;
    private const uint NiifInfo = 0x1;
    private const uint NiifWarning = 0x2;
    private const uint NiifError = 0x3;
    private const uint NiifNoSound = 0x10;
    private const uint IconId = 1;
    private const int TipCapacity = 128;
    private const int InfoCapacity = 256;
    private const int TitleCapacity = 64;

    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<OperationResult> ShowAsync(AppNotification notification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!Add(notification, out var error))
                return OperationResult.Fail(OperationErrorCode.Unknown, error);

            try
            {
                await Task.Delay(visibleFor, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                Remove();
            }

            return OperationResult.Ok();
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    /// <summary>Tamanho esperado de <c>NOTIFYICONDATAW</c> (usado em <c>cbSize</c>). Exposto para teste de layout.</summary>
    internal static int StructSize => Unsafe.SizeOf<NotifyIconDataW>();

    /// <summary>Ícone de balão correspondente à severidade (<c>dwInfoFlags</c>).</summary>
    internal static uint MapFlags(NotificationSeverity severity) => severity switch
    {
        NotificationSeverity.Error => NiifError,
        NotificationSeverity.Warning => NiifWarning,
        _ => NiifInfo,
    };

    private static bool Add(AppNotification notification, out string error)
    {
        var data = new NotifyIconDataW
        {
            cbSize = (uint)StructSize,
            uID = IconId,
            // Com hWnd nulo, NIM_ADD falha com E_FAIL neste Windows; a janela da área de trabalho foi a que funcionou (smoke real).
            hWnd = GetDesktopWindow(),
            uFlags = NifIcon | NifTip | NifInfo,
            hIcon = LoadIconW(0, IdiApplication),
            dwInfoFlags = MapFlags(notification.Severity)
                | (notification.Category == NotificationCategory.OperationProgress ? NiifNoSound : 0),
        };

        WriteFixed(ref data.szTip, TipCapacity, "WinProvision");
        WriteFixed(ref data.szInfoTitle, TitleCapacity, notification.Title);
        WriteFixed(ref data.szInfo, InfoCapacity, notification.Body);

        if (ShellNotifyIconW(NimAdd, ref data))
        {
            error = string.Empty;
            return true;
        }

        error = $"Shell_NotifyIconW(NIM_ADD) falhou com código {Marshal.GetLastPInvokeError()}.";
        return false;
    }

    private static void Remove()
    {
        var data = new NotifyIconDataW
        {
            cbSize = (uint)StructSize,
            uID = IconId,
        };

        ShellNotifyIconW(NimDelete, ref data);
    }

    /// <summary>Copia <paramref name="text"/> para um buffer WCHAR fixo, truncando e terminando em nulo.</summary>
    private static void WriteFixed<TBuffer>(ref TBuffer buffer, int capacity, string text) where TBuffer : struct
    {
        var target = MemoryMarshal.CreateSpan(ref Unsafe.As<TBuffer, ushort>(ref buffer), capacity);
        target.Clear();
        var source = MemoryMarshal.Cast<char, ushort>(text.AsSpan(0, Math.Min(text.Length, capacity - 1)));
        source.CopyTo(target);
    }

    [LibraryImport("user32.dll", EntryPoint = "GetDesktopWindow")]
    private static partial nint GetDesktopWindow();

    [LibraryImport("user32.dll", EntryPoint = "LoadIconW", SetLastError = true)]
    private static partial nint LoadIconW(nint instance, nint iconName);

    [LibraryImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShellNotifyIconW(uint message, ref NotifyIconDataW data);

    [InlineArray(TipCapacity)]
    private struct TipBuffer
    {
        private ushort _element;
    }

    [InlineArray(InfoCapacity)]
    private struct InfoBuffer
    {
        private ushort _element;
    }

    [InlineArray(TitleCapacity)]
    private struct TitleBuffer
    {
        private ushort _element;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NotifyIconDataW
    {
        public uint cbSize;
        public nint hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public nint hIcon;
        public TipBuffer szTip;
        public uint dwState;
        public uint dwStateMask;
        public InfoBuffer szInfo;
        public uint uTimeoutOrVersion;
        public TitleBuffer szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public nint hBalloonIcon;
    }
}
