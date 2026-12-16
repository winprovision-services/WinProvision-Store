// Origem: UniGetUI.PackageEngine.Operations/LockedFiles/RestartManager.cs (MIT License) — Copyright (c) 2025 Martí Climent.
// Fluxo adaptado: RmStartSession -> RmRegisterResources -> RmGetList (com ERROR_MORE_DATA) -> RmEndSession.
// Mudanças: reimplementado com CsWin32 (NativeMethods.txt) em vez de DllImport manual; sem logger/UI; API restrita a IFileLockDetector.
// Ver THIRD-PARTY-NOTICES.md.
using Windows.Win32;
using Windows.Win32.Foundation;
using System.Runtime.InteropServices;
using Windows.Win32.System.RestartManager;
using WinProvision.Contracts.Operations;

namespace WinProvision.Core.WindowsApi;

/// <summary>
/// Lista os processos que mantêm arquivos bloqueados via Restart Manager. Arquivos inexistentes são ignorados.
/// Não encerra nenhum processo: apenas informa nome e PID para que o chamador decida como agir.
/// </summary>
public sealed class RestartManagerLockDetector : IFileLockDetector
{
    private const int MaxAttempts = 4;

    public Task<OperationResult<IReadOnlyList<LockingProcess>>> DetectAsync(
        IReadOnlyCollection<string> filePaths,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filePaths);
        cancellationToken.ThrowIfCancellationRequested();

        var existing = filePaths
            .Where(static p => !string.IsNullOrWhiteSpace(p))
            .Select(Path.GetFullPath)
            .Where(File.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (existing.Length == 0)
            return Task.FromResult(OperationResults.Ok<IReadOnlyList<LockingProcess>>(Array.Empty<LockingProcess>()));

        return Task.FromResult(Detect(existing));
    }

    internal static OperationResult<IReadOnlyList<LockingProcess>> Detect(string[] files)
    {
        Span<char> sessionKey = stackalloc char[(int)PInvoke.CCH_RM_SESSION_KEY + 1];
        var start = PInvoke.RmStartSession(out var session, sessionKey);
        if (start != WIN32_ERROR.ERROR_SUCCESS)
            return Fail($"Restart Manager indisponível (erro {(uint)start}).", OperationErrorCode.Unknown, (uint)start);

        try
        {
            var register = RegisterFiles(session, files);
            if (register != WIN32_ERROR.ERROR_SUCCESS)
                return Fail($"Falha ao registrar arquivos no Restart Manager (erro {(uint)register}).", OperationErrorCode.Unknown, (uint)register);

            return ListProcesses(session);
        }
        finally
        {
            PInvoke.RmEndSession(session);
        }
    }

    // Usa a sobrecarga de ponteiros (não a de Span): o helper de Span gerado pelo CsWin32 falha ao liberar
    // handles quando as listas de aplicações/serviços estão vazias.
    private static WIN32_ERROR RegisterFiles(uint session, string[] files)
    {
        var buffers = new nint[files.Length];
        try
        {
            for (var i = 0; i < files.Length; i++)
                buffers[i] = Marshal.StringToHGlobalUni(files[i]);

            unsafe
            {
                var pointers = new PCWSTR[files.Length];
                for (var i = 0; i < files.Length; i++)
                    pointers[i] = new PCWSTR((char*)buffers[i]);

                fixed (PCWSTR* files0 = pointers)
                {
                    return PInvoke.RmRegisterResources(session, (uint)pointers.Length, files0, 0, null, 0, null);
                }
            }
        }
        finally
        {
            foreach (var buffer in buffers)
                Marshal.FreeHGlobal(buffer);
        }
    }

    private static OperationResult<IReadOnlyList<LockingProcess>> ListProcesses(uint session)
    {
        uint needed = 0;
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var capacity = Math.Max(needed, 1u);
            var info = new RM_PROCESS_INFO[capacity];
            var count = capacity;

            WIN32_ERROR code;
            var processes = new List<LockingProcess>();
            unsafe
            {
                fixed (RM_PROCESS_INFO* infoPtr = info)
                {
                    code = PInvoke.RmGetList(session, out needed, ref count, infoPtr, out _);
                    if (code == WIN32_ERROR.ERROR_SUCCESS)
                    {
                        for (var i = 0; i < count; i++)
                        {
                            var name = new string((char*)&infoPtr[i].strAppName, 0, 256);
                            processes.Add(Describe(infoPtr[i], TrimNul(name)));
                        }
                    }
                }
            }

            if (code == WIN32_ERROR.ERROR_SUCCESS)
                return OperationResults.Ok<IReadOnlyList<LockingProcess>>(processes);

            if (code != WIN32_ERROR.ERROR_MORE_DATA)
                return Fail($"Falha ao listar processos bloqueadores (erro {(uint)code}).", OperationErrorCode.Unknown, (uint)code);
        }

        return Fail("A lista de processos bloqueadores mudou durante a consulta; tente novamente.", OperationErrorCode.Timeout, null);
    }

    private static LockingProcess Describe(in RM_PROCESS_INFO info, string applicationName)
    {
        var processId = (int)info.Process.dwProcessId;
        var time = info.Process.ProcessStartTime;
        var startTime = ((long)(uint)time.dwHighDateTime << 32) | (uint)time.dwLowDateTime;
        var kind = (int)info.ApplicationType switch
        {
            1 or 2 => LockingProcessKind.Window,
            3 => LockingProcessKind.Service,
            4 => LockingProcessKind.Explorer,
            5 => LockingProcessKind.Console,
            1000 => LockingProcessKind.Critical,
            _ => LockingProcessKind.Unknown,
        };

        var executable = "";
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(processId);
            executable = process.ProcessName + ".exe";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
        }

        return new LockingProcess(processId, applicationName, kind, startTime, executable);
    }

    private static string TrimNul(string value)
    {
        var index = value.IndexOf('\0');
        return index >= 0 ? value[..index] : value;
    }

    private static OperationResult<IReadOnlyList<LockingProcess>> Fail(string message, OperationErrorCode code, uint? nativeCode) =>
        OperationResults.Fail<IReadOnlyList<LockingProcess>>(code, message, nativeCode is null ? null : (int)nativeCode.Value);
}
