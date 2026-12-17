// Fachada portada de UniGetUI.Core.Logging.Logger — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-52).
using System.Runtime.CompilerServices;

namespace WinProvision.Core.Diagnostics;

/// <summary>
/// Log do aplicativo (<c>app.log</c>). Sem <see cref="Initialize"/> (testes, ferramentas) nada é gravado.
/// </summary>
public static class AppLog
{
    private static volatile IStructuredLogger? _sink;

    public static void Initialize(IStructuredLogger? sink) => _sink = sink;

    public static void Debug(string message, [CallerMemberName] string caller = "") => Write(LogLevel.Debug, message, null, caller);

    public static void Info(string message, [CallerMemberName] string caller = "") => Write(LogLevel.Info, message, null, caller);

    public static void Warn(string message, [CallerMemberName] string caller = "") => Write(LogLevel.Warning, message, null, caller);

    public static void Error(string message, [CallerMemberName] string caller = "") => Write(LogLevel.Error, message, null, caller);

    public static void Error(Exception exception, [CallerMemberName] string caller = "") =>
        Write(LogLevel.Error, "Exceção não tratada", exception, caller);

    private static void Write(LogLevel level, string message, Exception? exception, string caller) =>
        _sink?.Log(level, caller, message, exception);
}
