// Porte adaptado de UniGetUI.PackageEngine.Classes.Manager.Classes.BundleImportFilter — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-43).
// Revisa o que uma coleção pede além de instalar o pacote. O WinProvision Store segue o padrão do UniGetUI:
// argumentos personalizados e comandos pré/pós operação vindos de arquivo são removidos na importação.
using System.Text.Json.Nodes;

namespace WinProvision.Gui.Features.Bundles;

public sealed record BundleFinding(string Label, string Value, bool HighRisk, bool Removed, bool KeptByPermission = false);

/// <summary>O que o usuário permitiu manter de um arquivo de coleção. Padrão: nada (remove tudo).</summary>
public sealed record BundleImportPolicy(bool Arguments = false, bool Commands = false)
{
    public static readonly BundleImportPolicy Default = new();
}

public sealed record BundleReportPackage(string Name, string Id, string Manager, IReadOnlyList<BundleFinding> Findings)
{
    public bool HasHighRisk => Findings.Any(finding => finding.HighRisk);
}

public sealed record BundleSecurityReport(IReadOnlyList<BundleReportPackage> Packages)
{
    public bool IsEmpty => Packages.Count == 0;

    public bool HasHighRisk => Packages.Any(package => package.HasHighRisk);
}

public static class BundleImportFilter
{
    private static readonly (string Field, string Label)[] ArgumentLists =
    [
        ("CustomParameters_Install", "Argumentos personalizados de instalação"),
        ("CustomParameters_Update", "Argumentos personalizados de atualização"),
        ("CustomParameters_Uninstall", "Argumentos personalizados de desinstalação"),
    ];

    private static readonly (string Field, string Label)[] Commands =
    [
        ("PreInstallCommand", "Comando antes da instalação"),
        ("PostInstallCommand", "Comando depois da instalação"),
        ("PreUpdateCommand", "Comando antes da atualização"),
        ("PostUpdateCommand", "Comando depois da atualização"),
        ("PreUninstallCommand", "Comando antes da desinstalação"),
        ("PostUninstallCommand", "Comando depois da desinstalação"),
    ];

    /// <summary>Remove de <paramref name="options"/> o que não pode vir de um arquivo e devolve o que foi encontrado.</summary>
    public static List<BundleFinding> Apply(JsonObject options, BundleImportPolicy? policy = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        policy ??= BundleImportPolicy.Default;
        var findings = new List<BundleFinding>();

        foreach (var (field, label) in ArgumentLists)
        {
            var values = Strings(options, field);
            if (values.Count > 0)
                Report(findings, options, field, label, string.Join(", ", values), policy.Arguments);
        }

        // Processos a encerrar não têm permissão própria: continuam sempre removidos.
        var kill = Strings(options, "KillBeforeOperation");
        if (kill.Count > 0)
            Report(findings, options, "KillBeforeOperation", "Processos encerrados antes da operação", string.Join(", ", kill), keep: false);

        foreach (var (field, label) in Commands)
        {
            var value = Text(options, field);
            if (value.Length > 0)
                Report(findings, options, field, label, value, policy.Commands);
        }

        var installerArguments = Text(options, "CustomArguments");
        if (installerArguments.Length > 0)
            Report(findings, options, "CustomArguments", "Argumentos para o instalador", installerArguments, policy.Arguments);

        var version = Text(options, "Version");
        if (version.Length > 0 && !BundleInstallScript.IsSafeValue(version))
        {
            findings.Add(new BundleFinding("Versão solicitada", version, HighRisk: true, Removed: true));
            options.Remove("Version");
        }

        if (Flag(options, "SkipHashCheck"))
            findings.Add(new BundleFinding("Verificação de integridade do instalador desativada", "", HighRisk: true, Removed: false));
        if (Flag(options, "RunAsAdministrator"))
            findings.Add(new BundleFinding("Executa como administrador", "", HighRisk: false, Removed: false));

        var location = Text(options, "CustomInstallLocation");
        if (location.Length > 0)
        {
            findings.Add(new BundleFinding("Local de instalação personalizado", location, HighRisk: false, Removed: true));
            options.Remove("CustomInstallLocation");
        }

        return findings;
    }

    private static void Report(List<BundleFinding> findings, JsonObject options, string field, string label, string value, bool keep)
    {
        findings.Add(new BundleFinding(label, value, HighRisk: true, Removed: !keep, KeptByPermission: keep));
        if (!keep)
            options.Remove(field);
    }

    internal static string Text(JsonObject options, string field) =>
        options[field] is JsonValue value && value.TryGetValue<string>(out var text) ? text : "";

    internal static bool Flag(JsonObject options, string field) =>
        options[field] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;

    internal static List<string> Strings(JsonObject options, string field) =>
        options[field] is JsonArray array
            ? array.Select(item => item is JsonValue value && value.TryGetValue<string>(out var text) ? text : "")
                .Where(text => text.Length > 0).ToList()
            : [];
}
