using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using AvaloniaEdit;
using Everywhere.Views;

namespace Posyra.Framelet.Platform;

/// <summary>Preserve a selection across picker focus loss using offsets only, never field contents.</summary>
internal sealed class EditorPosition : IDisposable
{
    private readonly Control _owner;
    private readonly TextEditor? _input;
    private readonly int _start, _end;
    private bool _blurred;
    public bool IsCurrent { get; private set; } = true;

    public EditorPosition(Control owner)
    {
        _owner = owner;
        if (owner is TextBox box) (_start, _end) = (box.SelectionStart, box.SelectionEnd);
        else
        {
            _input = owner.GetVisualDescendants().OfType<TextEditor>().FirstOrDefault();
            if (_input is null) IsCurrent = false;
            else (_start, _end) = (_input.SelectionStart, _input.SelectionStart + _input.SelectionLength);
        }
        owner.PropertyChanged += Changed;
    }

    private void Changed(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == TextBox.TextProperty || change.Property == ChatTextEditor.TextProperty ||
            change.Property == ChatTextEditor.LeadingContentProperty) IsCurrent = false;
        if (change.Property == Control.IsKeyboardFocusWithinProperty && !_owner.IsKeyboardFocusWithin) _blurred = true;
    }

    public bool Matches => IsCurrent && (_owner is TextBox box
        ? box.SelectionStart == _start && box.SelectionEnd == _end
        : _input is { IsKeyboardFocusWithin: true } && _input.SelectionStart == _start && _input.SelectionLength == _end - _start);

    public void RestoreAfterBlur()
    {
        // Some desktop backends collapse a selection when the owner resigns key status.
        // Respect an explicitly changed selection, caret move or intervening edit.
        if (!_blurred || !IsCurrent || !_owner.IsKeyboardFocusWithin || Matches || _start == _end) return;
        if (_owner is TextBox box && box.SelectionStart == box.SelectionEnd)
        {
            box.SelectionStart = _start;
            box.SelectionEnd = _end;
        }
        else if (_input is { IsKeyboardFocusWithin: true, SelectionLength: 0, Document: { } document } && _end <= document.TextLength)
            _input.Select(_start, _end - _start);
    }

    public void Dispose() => _owner.PropertyChanged -= Changed;
}
