// Adaptado de UniGetUI (MIT License) — Copyright (c) 2025 Martí Climent.
// Origem: UniGetUI.PackageOperations/ProgressLineCollapser.cs
// Mudanças: tipo de linha próprio (OutputLineKind) em vez de AbstractOperation.LineType; sem dependências da UI.
// Ver THIRD-PARTY-NOTICES.md.

namespace WinProvision.Engine.Base.Parsing;

/// <summary>Classification of a single line of process output.</summary>
public enum OutputLineKind
{
    Information = 0,
    Progress = 1,
    Verbose = 2,
    Error = 3
}

/// <summary>Whether a new line is appended to the log or replaces the last rendered line.</summary>
public enum LineFold
{
    Append = 0,
    ReplaceLast = 1
}

/// <summary>
/// Folds a live output stream for in-place display: progress indicators (carriage-return redraws such as
/// spinners or download bars) repaint the previous line instead of stacking up. The first non-progress line
/// that follows settles into that same line.
/// </summary>
public sealed class ProgressLineCollapser
{
    private bool _lastWasProgress;

    public LineFold Next(OutputLineKind kind)
    {
        bool wasProgress = _lastWasProgress;
        _lastWasProgress = kind == OutputLineKind.Progress;
        return wasProgress ? LineFold.ReplaceLast : LineFold.Append;
    }
}
