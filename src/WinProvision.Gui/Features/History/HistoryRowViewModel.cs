// Porte adaptado de UniGetUI.Avalonia.ViewModels.Pages.LogPages.OperationHistoryRowViewModel — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-38).
using WinProvision.Platform.Localization;
using System.Collections;
using System.Globalization;
using WinProvision.Contracts.Operations;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Features.History;

/// <summary>Linha do histórico: projeção somente leitura de um registro persistido.</summary>
public sealed class HistoryRowViewModel(OperationHistoryEntry entry)
{
    public OperationHistoryEntry Entry { get; } = entry;

    public string TargetName => Entry.Name.Length > 0 ? Entry.Name : Entry.PackageId;

    public string PackageId => Entry.PackageId;

    public string KindLabel => OperationText.Kind(Entry.Action);

    public string KindIconPath => OperationText.IconPath(Entry.Action);

    public string VersionChange =>
        Entry.VersionAfter.Length > 0 && Entry.VersionBefore.Length > 0 && Entry.VersionBefore != Entry.VersionAfter
            ? $"{Entry.VersionBefore} → {Entry.VersionAfter}"
            : Entry.VersionBefore.Length > 0 ? Entry.VersionBefore : Entry.VersionAfter;

    public string SourceLabel => ProviderDisplayNames.For(Entry.ProviderId);

    public string StatusKey => Entry.Status switch
    {
        OperationStatus.NeedsReboot => "reboot",
        OperationStatus.Success or OperationStatus.PartialSuccess => "success",
        OperationStatus.Cancelled => "cancelled",
        _ => "failed",
    };

    public string StatusLabel => Entry.Status switch
    {
        OperationStatus.NeedsReboot => Localizer.T("Restart required (history)"),
        OperationStatus.Success or OperationStatus.PartialSuccess => Localizer.T("Successful"),
        OperationStatus.Cancelled => Localizer.T("Cancelled (history)"),
        _ => Localizer.T("Failed"),
    };

    public StatusBadgeSeverity StatusSeverity => Entry.Status switch
    {
        OperationStatus.NeedsReboot => StatusBadgeSeverity.Warning,
        OperationStatus.Success or OperationStatus.PartialSuccess => StatusBadgeSeverity.Success,
        OperationStatus.Cancelled => StatusBadgeSeverity.Info,
        _ => StatusBadgeSeverity.Error,
    };

    public string StatusTooltip => Entry.ExitCode is { } code ? string.Format(Localizer.T("{0} (Exit code: {1})"), StatusLabel, code) : StatusLabel;

    public string TimestampLabel => FormatRelative(Entry.Timestamp, DateTimeOffset.UtcNow);

    public string TimestampTooltip => Entry.Timestamp.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);

    public static string FormatRelative(DateTimeOffset timestamp, DateTimeOffset now)
    {
        var delta = now - timestamp;
        if (delta.TotalMinutes < 1) return Localizer.T("just now");
        if (delta.TotalMinutes < 60) return string.Format(Localizer.T("{0} min ago"), (int)delta.TotalMinutes);
        if (delta.TotalHours < 24) return string.Format(Localizer.T("{0} h ago"), (int)delta.TotalHours);
        if (delta.TotalDays < 7) return string.Format(Localizer.T("{0} d ago"), (int)delta.TotalDays);
        return timestamp.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    }

    /// <summary>Resumo de uma linha, pronto para colar num relato de erro.</summary>
    public string DetailsSummary
    {
        get
        {
            var parts = new List<string> { SourceLabel, $"{TargetName} ({PackageId})", KindLabel };
            if (VersionChange.Length > 0) parts.Add(VersionChange);
            parts.Add(StatusLabel);
            if (Entry.ExitCode is { } code) parts.Add(string.Format(Localizer.T("exit {0}"), code));
            if (Entry.Message is { Length: > 0 } message) parts.Add(message);
            return string.Join(" · ", parts);
        }
    }
}

/// <summary>Comparador sem reflexão (seguro para NativeAOT) para a ordenação por cabeçalho.</summary>
public sealed class HistoryRowComparer(string key) : IComparer
{
    public int Compare(object? x, object? y)
    {
        if (x is not HistoryRowViewModel a || y is not HistoryRowViewModel b)
            return 0;

        return key switch
        {
            "kind" => Text(a.KindLabel, b.KindLabel),
            "package" => Text(a.TargetName, b.TargetName),
            "version" => Text(a.VersionChange, b.VersionChange),
            "source" => Text(a.SourceLabel, b.SourceLabel),
            "status" => Text(a.StatusLabel, b.StatusLabel),
            "date" => a.Entry.Timestamp.CompareTo(b.Entry.Timestamp),
            _ => 0,
        };
    }

    private static int Text(string a, string b) => string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
}
