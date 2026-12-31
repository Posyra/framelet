using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using AvaloniaEdit;
using Everywhere.ViewModels;
using Everywhere.Views;
using Posyra.Framelet.Services;
using static Posyra.Framelet.Core.Tr;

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

    public bool IsWritable => _input is null or { IsReadOnly: false };

    public void CheckTextLimit(TextBox box, string text)
    {
        if (box.MaxLength > 0 && (box.Text?.Length ?? 0) - Math.Abs(_end - _start) + text.Length > box.MaxLength)
            throw TooLong();
    }

    private static UserNotice TooLong() => new(Of("文字超出输入框上限，未修改原文。", "The text exceeds the input limit. Nothing was changed."));

    public bool Commit(ChatTextEditor editor, string text, Func<bool> current)
    {
        if (_input is not { IsReadOnly: false, Document: { } document } || !Matches || editor.IsComposing) return false;
        text = text.Replace(ChatTextEditor.ObjectReplacementCharacter.ToString(), string.Empty, StringComparison.Ordinal);
        if (text.Length == 0) return false;
        var first = editor.LeadingContent is null ? 0 : 1;
        var replacing = Math.Max(0, _end - Math.Max(first, _start));
        var limit = ChatWindowViewModel.ChatInputAreaTextMaxLength;
        if (editor.MaxLength > 0) limit = Math.Min(limit, editor.MaxLength);
        if (document.TextLength - first - replacing + text.Length > limit) throw TooLong();
        // A dismissible session commits the literal selection in one native undo step,
        // preserving leading strategies, whitespace and pre-existing IME ownership.
        if (!editor.TryBeginComposition(new() { Mode = ChatTextCompositionMode.DismissOnInput }, out var session)) return false;
        using (session)
        {
            if (!current()) return false;
            session.Commit(text);
            return true;
        }
    }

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
