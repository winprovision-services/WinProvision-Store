// Porte adaptado de UniGetUI.Avalonia.Views.Controls.LinkTextBlock — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-34-DETAILS).
// Versão enxuta: links clicáveis dentro de um único bloco selecionável, com cursor de mão, dica de ferramenta e
// "Copiar link" / "Copiar" no menu de contexto. Não porta a navegação por teclado nem os pares de automação do original.
using WinProvision.Platform.Localization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace WinProvision.Gui.Shared.Controls;

/// <summary>Bloco de texto rico e selecionável cujos links ficam dentro do próprio texto.</summary>
public class LinkTextBlock : SelectableTextBlock
{
    private const double DragThreshold = 4;
    private static readonly TimeSpan DefaultDoubleClickTime = TimeSpan.FromMilliseconds(500);
    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);
    private static readonly Cursor TextCursor = new(StandardCursorType.Ibeam);

    internal sealed record Link(int Start, int Length, string Text, string? Url, Action Activate);

    private sealed record Tip(int Start, int Length, string Text);

    private readonly List<Link> _links = [];
    private readonly List<Tip> _tips = [];
    private readonly DispatcherTimer _pendingActivation = new();
    private readonly MenuItem _copySelectionItem;
    private readonly MenuItem _copyLinkItem;
    private Link? _pressedLink;
    private Link? _contextLink;
    private Link? _activationLink;
    private Point _pressOrigin;

    // A posição é contada aqui, pois precisa bater com o layout do texto.
    private int _length;
    private bool _atLineStart;

    public LinkTextBlock()
    {
        TextWrapping = TextWrapping.Wrap;
        // Sem fundo, só os pixels dos glifos recebem o ponteiro, e arrastes entre palavras falhariam.
        Background = Brushes.Transparent;
        Inlines = new InlineCollection();

        // Tunnel: o teste de acerto roda antes da seleção padrão, que descarta o layout do texto.
        AddHandler(PointerPressedEvent, OnLinkPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, OnLinkPointerReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        _pendingActivation.Tick += (_, _) =>
        {
            _pendingActivation.Stop();
            _activationLink?.Activate();
            _activationLink = null;
        };

        _copySelectionItem = new MenuItem { Header = Localizer.T("Copy") };
        _copySelectionItem.Click += async (_, _) => await CopyToClipboardAsync(SelectedPlainText);
        _copyLinkItem = new MenuItem { Header = Localizer.T("Copy link") };
        _copyLinkItem.Click += async (_, _) => await CopyToClipboardAsync(_contextLink?.Url);

        var flyout = new MenuFlyout();
        flyout.Items.Add(_copySelectionItem);
        flyout.Items.Add(_copyLinkItem);
        flyout.Opening += (_, _) =>
        {
            _copySelectionItem.IsEnabled = !string.IsNullOrEmpty(SelectedPlainText);
            _copyLinkItem.IsVisible = !string.IsNullOrEmpty(_contextLink?.Url);
        };
        ContextFlyout = flyout;
    }

    // Os temas casam pelo tipo exato; sem isso o tema de SelectableTextBlock (e a cor de seleção) é ignorado.
    protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

    internal IReadOnlyList<Link> Links => _links;

    public string SelectedPlainText =>
        Inlines?.Text is { } text
            ? text.Substring(
                Math.Clamp(Math.Min(SelectionStart, SelectionEnd), 0, text.Length),
                Math.Clamp(Math.Abs(SelectionEnd - SelectionStart), 0, text.Length))
            : string.Empty;

    public void Clear()
    {
        _pendingActivation.Stop();
        _pressedLink = null;
        _activationLink = null;
        _contextLink = null;
        Inlines!.Clear();
        _links.Clear();
        _tips.Clear();
        _length = 0;
        _atLineStart = false;
        ClearSelection();
    }

    /// <summary>Inicia uma nova linha, a menos que o bloco esteja vazio ou já esteja no início de uma linha.</summary>
    public void StartLine()
    {
        if (_length > 0 && !_atLineStart)
            AddLineBreak();
    }

    public void AddRun(Run run, string? tooltip = null)
    {
        _atLineStart = false;
        int start = _length;
        Inlines!.Add(run);
        _length += run.Text?.Length ?? 0;
        if (tooltip is not null)
            _tips.Add(new Tip(start, _length - start, tooltip));
    }

    public void AddLineBreak()
    {
        Inlines!.Add(new LineBreak());
        _length += Environment.NewLine.Length;
        _atLineStart = true;
    }

    /// <summary>Adiciona um link. Com URL, o menu de contexto também oferece "Copiar link".</summary>
    public void AddLink(string text, string? url, Action activate, IBrush foreground, FontWeight? fontWeight = null)
    {
        var run = new Run(text)
        {
            Foreground = foreground,
            TextDecorations = global::Avalonia.Media.TextDecorations.Underline,
        };
        if (fontWeight is { } weight)
            run.FontWeight = weight;

        int start = _length;
        AddRun(run);
        _links.Add(new Link(start, text.Length, text, url, activate));
    }

    private Link? LinkAt(int position) =>
        _links.FirstOrDefault(l => position >= l.Start && position < l.Start + l.Length);

    private Tip? TipAt(Point point) =>
        CharacterAt(point) is { } position
            ? _tips.FirstOrDefault(t => position >= t.Start && position < t.Start + t.Length)
            : null;

    private Link? LinkAt(Point point) =>
        CharacterAt(point) is { } position ? LinkAt(position) : null;

    /// <summary>O caractere sob o ponteiro, ou nulo depois do fim de uma linha.</summary>
    private int? CharacterAt(Point point)
    {
        // TextPosition é o caret mais próximo; por isso usa-se o caractere atingido e a caixa dele.
        var local = point - new Point(Padding.Left, Padding.Top);
        int index = TextLayout.HitTestPoint(local).CharacterHit.FirstCharacterIndex;
        return TextLayout.HitTestTextPosition(index).Contains(local) ? index : null;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        // Testa o acerto antes de a base estender a seleção, o que descarta o layout.
        var point = e.GetPosition(this);
        bool selecting = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed;
        Cursor = !selecting && LinkAt(point) is not null ? HandCursor : TextCursor;
        if (_pressedLink is not null && IsBeyondDragThreshold(point))
            _pressedLink = null;
        ToolTip.SetTip(this, selecting ? null : TipAt(point)?.Text);
        base.OnPointerMoved(e);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        ToolTip.SetTip(this, null);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _pendingActivation.Stop();
        _pressedLink = null;
        _activationLink = null;
        base.OnDetachedFromVisualTree(e);
    }

    private bool IsBeyondDragThreshold(Point point)
    {
        var moved = point - _pressOrigin;
        return Math.Abs(moved.X) > DragThreshold || Math.Abs(moved.Y) > DragThreshold;
    }

    /// <summary>Ativa o link só num clique limpo; arrastes e cliques múltiplos continuam sendo seleção.</summary>
    private void OnLinkPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _pendingActivation.Stop();
        _activationLink = null;
        var point = e.GetCurrentPoint(this);

        if (point.Properties.IsRightButtonPressed)
        {
            _contextLink = LinkAt(point.Position);
            return;
        }

        // Shift+clique estende a seleção, então não pode abrir o link na extremidade.
        if (e.ClickCount > 1 || !point.Properties.IsLeftButtonPressed || e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            _pressedLink = null;
            return;
        }

        _pressedLink = LinkAt(point.Position);
        _pressOrigin = point.Position;
        _pendingActivation.Interval =
            Application.Current?.PlatformSettings?.GetDoubleTapTime(e.Pointer.Type) is { } doubleClickTime
            && doubleClickTime > TimeSpan.Zero
                ? doubleClickTime
                : DefaultDoubleClickTime;
    }

    private void OnLinkPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_pressedLink is not { } link || e.InitialPressMouseButton is not MouseButton.Left)
            return;

        _pressedLink = null;
        if (IsBeyondDragThreshold(e.GetPosition(this)))
            return;

        // Um clique simples num link não deve deixar um caret no texto.
        ClearSelection();
        _activationLink = link;
        _pendingActivation.Start();
    }

    private async Task CopyToClipboardAsync(string? text)
    {
        if (string.IsNullOrEmpty(text) || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
            return;

        await clipboard.SetTextAsync(text);
    }
}
