// Porte adaptado de UniGetUI (BundleInstallScript e PackageBundlesPage.GenerateCommandString) — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-43).
// Gera o script .ps1 de instalação. Os comandos rodam por cmd.exe: todo valor vindo da coleção é validado antes.
using System.Text;
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Features.Bundles;

public static class BundleInstallScript
{
    /// <summary>Verdadeiro quando o valor não tem caracteres que o cmd.exe interprete.</summary>
    public static bool IsSafeValue(string value) =>
        value.Length > 0 && value[0] != '-' && value.All(c => char.IsAsciiLetterOrDigit(c) || "._+- ()".Contains(c));

    /// <summary>Linha de comando do pacote; nulo quando não pode entrar no script.</summary>
    public static string? Command(PackageRow row, PackageInstallOptions options, bool skipHash)
    {
        if (row.State == PackageRowState.Incompatible || !IsSafeValue(row.Id))
            return null;
        if (options.Version is { } version && !IsSafeValue(version))
            return null;

        var command = new StringBuilder();
        switch (row.Identity.ProviderId)
        {
            case "chocolatey":
                command.Append("choco.exe install \"").Append(row.Id).Append("\" -y");
                break;
            case "winps" or "pwsh":
                // Id e versão já passaram por IsSafeValue; o script do módulo roda na edição correspondente.
                command.Append(row.Identity.ProviderId == "pwsh" ? "pwsh.exe" : "powershell.exe")
                    .Append(" -NoProfile -Command ")
                    .Append(row.Identity.ProviderId == "pwsh" ? "Install-PSResource -TrustRepository -AcceptLicense" : "Install-Module -Force")
                    .Append(" -Name '").Append(row.Id).Append('\'')
                    .Append(options.Scope == PackageScope.Machine ? " -Scope AllUsers" : " -Scope CurrentUser");
                if (options.Version is { Length: > 0 } moduleVersion)
                    command.Append(row.Identity.ProviderId == "pwsh" ? " -Version '" : " -RequiredVersion '").Append(moduleVersion).Append('\'');
                return command.ToString();
            case "winget" or "msstore":
                command.Append("winget.exe install --id \"").Append(row.Id).Append("\" --exact --source ")
                    .Append(row.Identity.ProviderId)
                    .Append(" --accept-source-agreements --accept-package-agreements")
                    .Append(options.Silent ? " --silent --disable-interactivity" : " --interactive");
                if (options.Scope == PackageScope.User)
                    command.Append(" --scope user");
                else if (options.Scope == PackageScope.Machine)
                    command.Append(" --scope machine");
                if (skipHash)
                    command.Append(" --ignore-security-hash");
                break;
            default:
                return null;
        }

        if (options.Version is { Length: > 0 } pinned)
            command.Append(" --version \"").Append(pinned).Append('"');
        if (options.Force)
            command.Append(" --force");
        return command.ToString();
    }

    public static string Generate(IReadOnlyList<(PackageRow Row, string? Command)> packages)
    {
        ArgumentNullException.ThrowIfNull(packages);
        var supported = packages.Where(item => item.Command is not null)
            .OrderBy(item => item.Row.Identity.ProviderId == "chocolatey")
            .ThenBy(item => item.Row.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var manual = packages.Where(item => item.Command is null)
            .Select(item => $"{item.Row.Name} ({item.Row.Id}) de {item.Row.Source.AsString_DisplayName}")
            .ToList();

        var names = string.Join('\n', supported.Select(item =>
            "Write-Host " + Quote($"  - {item.Row.Name} de {item.Row.Source.AsString_DisplayName}")));
        var commands = string.Join(",\n    ", supported.Select(item => Quote(item.Command!)));
        var manualBlock = manual.Count == 0
            ? ""
            : "Write-Host 'Estes pacotes precisam ser instalados manualmente:' -ForegroundColor Yellow\n"
                + string.Join('\n', manual.Select(line => "Write-Host " + Quote("  - " + line) + " -ForegroundColor Yellow"))
                + "\nWrite-Host \"\"";

        return $$"""
            Clear-Host
            Write-Host ""
            Write-Host "========================================================"
            Write-Host "     WinProvision Store - Script de instalação de pacotes" -ForegroundColor Cyan
            Write-Host "========================================================"
            Write-Host ""
            Write-Host "AVISOS:" -ForegroundColor Yellow
            Write-Host "  - A instalação por script é menos confiável que importar a coleção no WinProvision Store." -ForegroundColor Yellow
            Write-Host "  - Os pacotes usam as opções definidas no momento da criação deste script." -ForegroundColor Yellow
            Write-Host "  - Alguns pacotes podem exigir elevação. Considere executar este script como administrador." -ForegroundColor Yellow
            Write-Host "  - Use o parâmetro /DisablePausePrompts para pular as pausas." -ForegroundColor Yellow
            Write-Host ""
            if ($args[0] -ne "/DisablePausePrompts") { pause }
            Write-Host ""
            Write-Host "Este script tentará instalar os seguintes pacotes:"
            {{names}}
            Write-Host ""
            {{manualBlock}}
            if ($args[0] -ne "/DisablePausePrompts") { pause }
            Clear-Host

            $success_count=0
            $failure_count=0
            $results=""

            $commands= @(
                {{commands}}
            )

            foreach ($command in $commands) {
                $env:Path = (($env:Path -split ';') + ([Environment]::GetEnvironmentVariable('Path', 'Machine') -split ';') + ([Environment]::GetEnvironmentVariable('Path', 'User') -split ';') | Where-Object { $_ } | Select-Object -Unique) -join ';'
                Write-Host "Executando: $command" -ForegroundColor Yellow
                cmd.exe /C $command
                if ($LASTEXITCODE -eq 0) {
                    $success_count++
                    $results += "[  OK   ] $command`n"
                }
                else {
                    $failure_count++
                    $results += "[ FALHA ] $command`n"
                }
                Write-Host ""
            }

            Write-Host "========================================================"
            Write-Host "                  RESUMO"
            Write-Host "========================================================"
            Write-Host "Com sucesso: $success_count"
            Write-Host "Com falha: $failure_count"
            Write-Host ""
            Write-Host $results
            {{manualBlock}}
            if ($args[0] -ne "/DisablePausePrompts") { pause }
            exit $failure_count
            """;
    }

    // Aspas simples do PowerShell (inclusive as tipográficas) se escapam dobrando.
    private static string Quote(string value)
    {
        var text = new StringBuilder("'");
        foreach (var c in value)
        {
            if (char.IsControl(c))
                text.Append(' ');
            else if (c is '\'' or '‘' or '’' or '‚' or '‛')
                text.Append(c).Append(c);
            else
                text.Append(c);
        }

        return text.Append('\'').ToString();
    }
}
