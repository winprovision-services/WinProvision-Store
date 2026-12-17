// Porte adaptado de UniGetUI.Avalonia.Infrastructure.WindowsAvaloniaRenderingPolicy — Copyright (c) 2025 Martí Climent — MIT License.
// Mantida a detecção de GPU por DXGI (adaptador de software ou "Microsoft Basic Render Driver" não conta como GPU).
// Reescrita sem o Logger do UniGetUI; a preferência vem do settings.json do WinProvision. Ver THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;
using System.Text.Json;

namespace WinProvision.Gui.Shell;

/// <summary>
/// Decide, antes de o Avalonia iniciar, se a janela usa renderização por software (BLOCO-112): só em Windows sem GPU
/// de hardware e com a preferência ligada (padrão). O settings.json é lido com <see cref="JsonDocument"/> porque
/// nesse ponto nenhum serviço do aplicativo existe ainda.
/// </summary>
public static partial class RenderingPolicy
{
    private static readonly StrategyBasedComWrappers ComWrappers = new();

    /// <summary>Regra pura: software só com a preferência ligada e sem GPU de hardware.</summary>
    public static bool ShouldUseSoftware(bool autoSoftwareRendering, bool hasHardwareGpu) =>
        autoSoftwareRendering && !hasHardwareGpu;

    /// <summary>Lê <c>interface.autoSoftwareRendering</c>; arquivo ausente, ilegível ou sem a chave vale o padrão (ligado).</summary>
    public static bool ReadAutoPreference(string settingsPath)
    {
        try
        {
            if (!File.Exists(settingsPath) || new FileInfo(settingsPath).Length > 1024 * 1024)
                return true;

            using var document = JsonDocument.Parse(File.ReadAllBytes(settingsPath));
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("interface", out var section)
                && section.ValueKind == JsonValueKind.Object
                && section.TryGetProperty("autoSoftwareRendering", out var value)
                && value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                return value.GetBoolean();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Sem leitura, vale o padrão.
        }

        return true;
    }

    /// <summary>Caminho do settings.json do usuário (o mesmo da CLI e da composição).</summary>
    public static string DefaultSettingsPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinProvision", "settings.json");

    /// <summary>Decisão final para este processo. A detecção de GPU só roda quando a preferência está ligada.</summary>
    public static bool ShouldUseSoftwareRendering()
    {
        if (!OperatingSystem.IsWindows())
            return false;

        var auto = ReadAutoPreference(DefaultSettingsPath());
        return auto && ShouldUseSoftware(auto, DetectHardwareGpu());
    }

    [SupportedOSPlatform("windows")]
    private static bool DetectHardwareGpu()
    {
        try
        {
            var factoryIid = typeof(IDXGIFactory1).GUID;
            if (CreateDXGIFactory1(ref factoryIid, out var nativeFactory) != 0 || nativeFactory == IntPtr.Zero)
                return true; // Sem fábrica DXGI: assume que há GPU, o que mantém o comportamento padrão.

            try
            {
                var factory = (IDXGIFactory1)ComWrappers.GetOrCreateObjectForComInstance(nativeFactory, CreateObjectFlags.None);
                for (uint i = 0; ; i++)
                {
                    var hr = factory.EnumAdapters1(i, out var nativeAdapter);
                    if (hr != 0 || nativeAdapter == IntPtr.Zero)
                        break;

                    try
                    {
                        var adapter = (IDXGIAdapter1)ComWrappers.GetOrCreateObjectForComInstance(nativeAdapter, CreateObjectFlags.None);
                        unsafe
                        {
                            DXGI_ADAPTER_DESC1 desc = default;
                            if (adapter.GetDesc1((nint)(&desc)) != 0)
                                continue;

                            var isSoftware = (desc.Flags & DxgiAdapterFlagSoftware) != 0
                                || (desc.VendorId == MicrosoftVendorId && desc.DeviceId == BasicRenderDriverDeviceId);
                            if (!isSoftware)
                                return true;
                        }
                    }
                    finally
                    {
                        Marshal.Release(nativeAdapter);
                    }
                }

                return false;
            }
            finally
            {
                Marshal.Release(nativeFactory);
            }
        }
        catch (Exception ex) when (ex is COMException or DllNotFoundException or EntryPointNotFoundException
            or InvalidCastException or MarshalDirectiveException)
        {
            return true;
        }
    }

    [LibraryImport("dxgi.dll", EntryPoint = "CreateDXGIFactory1")]
    private static partial int CreateDXGIFactory1(ref Guid riid, out nint factory);

    private const uint DxgiAdapterFlagSoftware = 2;

    // O Microsoft Basic Render Driver (WARP) aparece com este par VendorId/DeviceId.
    private const uint MicrosoftVendorId = 0x1414;
    private const uint BasicRenderDriverDeviceId = 0x8C;

    [GeneratedComInterface]
    [Guid("770aae78-f26f-4dba-a829-253c83d1b387")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal partial interface IDXGIFactory1
    {
        [PreserveSig]
        int SetPrivateData(in Guid name, uint dataSize, nint data);

        [PreserveSig]
        int SetPrivateDataInterface(in Guid name, nint unknown);

        [PreserveSig]
        int GetPrivateData(in Guid name, ref uint dataSize, nint data);

        [PreserveSig]
        int GetParent(in Guid riid, out nint parent);

        [PreserveSig]
        int EnumAdapters(uint adapter, out nint adapterPointer);

        [PreserveSig]
        int MakeWindowAssociation(nint window, uint flags);

        [PreserveSig]
        int GetWindowAssociation(out nint window);

        [PreserveSig]
        int CreateSwapChain(nint device, nint description, out nint swapChain);

        [PreserveSig]
        int CreateSoftwareAdapter(nint module, out nint adapter);

        [PreserveSig]
        int EnumAdapters1(uint adapter, out nint adapterPointer);

        [PreserveSig]
        int IsCurrent();
    }

    [GeneratedComInterface]
    [Guid("29038f61-3839-4626-91fd-086879011a05")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal partial interface IDXGIAdapter1
    {
        [PreserveSig]
        int SetPrivateData(in Guid name, uint dataSize, nint data);

        [PreserveSig]
        int SetPrivateDataInterface(in Guid name, nint unknown);

        [PreserveSig]
        int GetPrivateData(in Guid name, ref uint dataSize, nint data);

        [PreserveSig]
        int GetParent(in Guid riid, out nint parent);

        [PreserveSig]
        int EnumOutputs(uint output, out nint outputPointer);

        [PreserveSig]
        int GetDesc(out nint description);

        [PreserveSig]
        int CheckInterfaceSupport(in Guid interfaceName, out long userModeVersion);

        [PreserveSig]
        int GetDesc1(nint description);
    }

    [StructLayout(LayoutKind.Explicit, Size = 312)]
    internal struct DXGI_ADAPTER_DESC1
    {
        [FieldOffset(256)]
        public uint VendorId;

        [FieldOffset(260)]
        public uint DeviceId;

        [FieldOffset(304)]
        public uint Flags;
    }
}
