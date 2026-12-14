// Parte da ativação manual baseada em UniGetUI.WindowsPackageManager.Interop/WindowsPackageManagerElevatedFactory.cs
// Copyright (c) Microsoft Corporation — MIT License. Origem: https://github.com/microsoft/winget-cli/blob/master/src/WinGetServer/WinGetServerManualActivation_Client.cpp
// Assinatura de WinGetServerManualActivation_CreateInstance e CLSID Prod de PackageManager reproduzidos do código de referência do UniGetUI (MIT).
using System.Diagnostics;
using System.Runtime.InteropServices;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Tools;

namespace WinProvision.Providers.WinGet.Interop.WinRt;

/// <summary>Outcome category of a manual COM activation attempt against <c>winrtact.dll</c>.</summary>
public enum WinRtActivationStatus
{
    /// <summary>The runtime object was created, reported the expected runtime class and was released cleanly.</summary>
    Activated = 0,

    /// <summary>The DLL exists and is verified, but it could not be loaded into the process.</summary>
    LibraryLoadFailed = 1,

    /// <summary>The DLL loaded but does not export <c>WinGetServerManualActivation_CreateInstance</c>.</summary>
    ExportMissing = 2,

    /// <summary>The COM runtime refused the activation, or the object reported an unexpected runtime class.</summary>
    ActivationFailed = 3
}

/// <summary>Facts about one activation attempt. <see cref="Hresult"/> is 0 when no HRESULT was produced.</summary>
public sealed record WinRtActivationProbe(WinRtActivationStatus Status, int Hresult, string Detail);

/// <summary>
/// Manual WinRT activation through the verified <c>winrtact.dll</c>, used when the packaged <c>CoCreateInstance</c> path is
/// not available (for example the elevated / <c>SYSTEM</c> context). AOT-safe: function pointers and source-generated
/// interop only. The created object is released before the library is unloaded.
/// Knows nothing about WinGet catalog or installation operations.
/// </summary>
public sealed class WinRtActivator
{
    /// <summary>Runtime class exposed by WinGet for the COM client API.</summary>
    public const string PackageManagerClassName = "Microsoft.Management.Deployment.PackageManager";

    /// <summary>CLSID of <see cref="PackageManagerClassName"/> in the production context.</summary>
    public static readonly Guid PackageManagerClsid = new("C53A4F16-787E-42A4-B304-29EFFB4BF597");

    /// <summary>IID used for the activation: <c>IUnknown</c>, so no WinGet-specific interface GUID is needed.</summary>
    public static readonly Guid UnknownIid = new("00000000-0000-0000-C000-000000000046");

    private const string ManualActivationExport = "WinGetServerManualActivation_CreateInstance";

    // IUnknown: 0 QueryInterface, 1 AddRef, 2 Release. IInspectable: 3 GetIids, 4 GetRuntimeClassName, 5 GetTrustLevel.
    private const int ReleaseSlot = 2;
    private const int GetRuntimeClassNameSlot = 4;

    private readonly IToolLocator _tools;

    public WinRtActivator(IToolLocator tools)
    {
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
    }

    /// <summary>
    /// Resolves the verified <c>winrtact.dll</c> and attempts the manual activation of <see cref="PackageManagerClsid"/>.
    /// A missing or hash-mismatched DLL is a failed operation; activation outcomes are reported as data in the probe.
    /// </summary>
    public async Task<OperationResult<WinRtActivationProbe>> ProbeAsync(CancellationToken cancellationToken = default)
    {
        var tool = await _tools.ResolveAsync(WinGetClient.WinRtActivatorToolName, cancellationToken).ConfigureAwait(false);
        if (tool.Value is null)
            return OperationResults.Fail<WinRtActivationProbe>(tool.ErrorCode, tool.Message ?? "winrtact.dll indisponível.", tool.NativeExitCode);

        return OperationResults.Ok(Activate(tool.Value.ExecutablePath));
    }

    private static WinRtActivationProbe Activate(string dllPath)
    {
        if (!NativeLibrary.TryLoad(dllPath, out var module))
            return new WinRtActivationProbe(WinRtActivationStatus.LibraryLoadFailed, 0, $"Não foi possível carregar '{Path.GetFileName(dllPath)}'.");

        try
        {
            if (!NativeLibrary.TryGetExport(module, ManualActivationExport, out var createInstance))
                return new WinRtActivationProbe(WinRtActivationStatus.ExportMissing, 0, $"'{Path.GetFileName(dllPath)}' não exporta {ManualActivationExport}.");

            return CreateAndVerify(createInstance);
        }
        finally
        {
            NativeLibrary.Free(module);
        }
    }

    private static unsafe WinRtActivationProbe CreateAndVerify(nint createInstance)
    {
        var clsid = PackageManagerClsid;
        var iid = UnknownIid;
        nint instance = 0;

        int hr;
        try
        {
            // winrtact.dll é código nativo do WinGet: uma exceção C++ que atravessa a fronteira chega como SEHException.
            hr = ((delegate* unmanaged<Guid*, Guid*, uint, nint*, int>)createInstance)(&clsid, &iid, 0, &instance);
        }
        catch (SEHException ex)
        {
            return new WinRtActivationProbe(WinRtActivationStatus.ActivationFailed, 0, $"{ManualActivationExport} lançou exceção nativa: {ex.Message}");
        }

        if (hr < 0 || instance == 0)
            return Failed(hr, ManualActivationExport);

        try
        {
            return VerifyRuntimeClass(instance);
        }
        finally
        {
            Release(instance);
        }
    }

    /// <summary>Reads <c>GetRuntimeClassName</c> from the created object and confirms it is the WinGet PackageManager.</summary>
    private static unsafe WinRtActivationProbe VerifyRuntimeClass(nint instance)
    {
        nint className = 0;
        var hr = ((delegate* unmanaged<nint, nint*, int>)((nint*)*(nint*)instance)[GetRuntimeClassNameSlot])(instance, &className);
        if (hr < 0 || className == 0)
            return Failed(hr, "GetRuntimeClassName");

        try
        {
            uint length;
            var buffer = WinRtNative.WindowsGetStringRawBuffer(className, &length);
            var actual = new string(buffer, 0, (int)length);
            if (!string.Equals(actual, PackageManagerClassName, StringComparison.Ordinal))
                return new WinRtActivationProbe(WinRtActivationStatus.ActivationFailed, 0, $"Classe de runtime inesperada: '{actual}'.");

            return new WinRtActivationProbe(WinRtActivationStatus.Activated, 0, actual);
        }
        finally
        {
            DeleteString(className);
        }
    }

    private static unsafe void Release(nint comObject)
    {
        var release = ((nint*)*(nint*)comObject)[ReleaseSlot];
        ((delegate* unmanaged<nint, uint>)release)(comObject);
    }

    private static void DeleteString(nint hstring)
    {
        var hr = WinRtNative.WindowsDeleteString(hstring);
        Debug.Assert(hr >= 0, "WindowsDeleteString falhou ao liberar HSTRING.");
    }

    private static WinRtActivationProbe Failed(int hresult, string step) =>
        new(WinRtActivationStatus.ActivationFailed, hresult, $"{step} retornou HRESULT 0x{unchecked((uint)hresult):X8}.");
}
