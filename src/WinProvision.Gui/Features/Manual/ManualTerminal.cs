// Porte de UniGetUI.Avalonia/Infrastructure/ManualInstallHelper.cs (OpenWindowsTerminal) — Copyright (c) 2025 Martí Climent —
// MIT License. Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md. Só a parte de Windows.
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace WinProvision.Gui.Features.Manual;

/// <summary>
/// Abre o Windows PowerShell e injeta o comando no buffer de entrada do próprio console (WriteConsoleInput): ele aparece
/// digitado no primeiro prompt, para o usuário revisar e apertar Enter. Nada é executado sozinho.
/// </summary>
internal static class ManualTerminal
{
    public static bool TryOpen(string command)
    {
        // Um caractere de controle digitado no console executaria a linha.
        if (string.IsNullOrWhiteSpace(command) || command.Any(char.IsControl))
            return false;

        var script = "$ErrorActionPreference = 'SilentlyContinue'\n"
            + "$cmd = '" + command.Replace("'", "''").Replace("\u2018", "\u2018\u2018").Replace("\u2019", "\u2019\u2019")
                .Replace("\u201A", "\u201A\u201A").Replace("\u201B", "\u201B\u201B") + "'\n"
            + ConsoleInjector
            + "[WinProvisionConsoleInjector]::Type($cmd)\n";

        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
                Arguments = "-NoExit -ExecutionPolicy Bypass -EncodedCommand "
                    + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)),
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                UseShellExecute = true,
            });
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    private const string ConsoleInjector = """
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class WinProvisionConsoleInjector {
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern IntPtr GetStdHandle(int nStdHandle);
    [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)]
    static extern bool WriteConsoleInputW(IntPtr h, INPUT_RECORD[] r, uint n, out uint w);
    [StructLayout(LayoutKind.Explicit)]
    public struct INPUT_RECORD { [FieldOffset(0)] public ushort EventType; [FieldOffset(4)] public KEY_EVENT_RECORD KeyEvent; }
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    public struct KEY_EVENT_RECORD { public int bKeyDown; public ushort wRepeatCount; public ushort wVirtualKeyCode; public ushort wVirtualScanCode; public char UnicodeChar; public uint dwControlKeyState; }
    public static void Type(string text) {
        IntPtr h = GetStdHandle(-10);
        var recs = new INPUT_RECORD[text.Length * 2];
        int i = 0;
        foreach (char c in text) {
            recs[i].EventType = 1; recs[i].KeyEvent = new KEY_EVENT_RECORD { bKeyDown = 1, wRepeatCount = 1, UnicodeChar = c }; i++;
            recs[i].EventType = 1; recs[i].KeyEvent = new KEY_EVENT_RECORD { bKeyDown = 0, wRepeatCount = 1, UnicodeChar = c }; i++;
        }
        uint w; WriteConsoleInputW(h, recs, (uint)recs.Length, out w);
    }
}
"@

""";}
