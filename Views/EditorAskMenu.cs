using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using static Posyra.Framelet.Core.Tr;
using static Posyra.Framelet.Ui.Kit;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

internal sealed partial class EditorWindow
{
    private sealed record AskChoice(Recipe Recipe, AssistantLabel Assistant, ChatTarget Target, bool IsDraft, ChatDestination? Origin);

    private readonly Button _askButton;
    private readonly List<(Button Button, Action Pick)> _askItems = [];
    private Border? _askMenu;
    private IDisposable? _askDelay;
    private bool _keepAskOpen;

    private Button CreateAskButton()
    {
        var label = Of("提问", "Ask");
        var button = _k.Surface(Row(4, _k.Icon(Glyph.Sparkles, 17, _k.Accent),
            _k.Text(label, 12.5, _k.Accent, FontWeight.SemiBold), _k.Icon(Glyph.ChevronDown, 13, _k.Accent)),
            label, () => OpenAskMenu(true), Tone.Accent).Named("Ask");
        button.Height = 32;
        button.Padding = new Thickness(9, 0, 7, 0);
        button.CornerRadius = new CornerRadius(8);
        AutomationProperties.SetHelpText(button, Of("展开快捷提问菜单。按 F2 编辑问题。", "Open the quick question menu. Press F2 to edit a question."));
        button.PointerEntered += (_, e) =>
        {
            ClearAskDelay();
            if (_askMenu is not null || e.Pointer.Type == PointerType.Touch || e.GetCurrentPoint(button).Properties.IsLeftButtonPressed) return;
            _askDelay = DispatcherTimer.RunOnce(() =>
            {
                _askDelay = null;
                if (button.IsPointerOver) OpenAskMenu(false);
            }, TimeSpan.FromMilliseconds(120));
        };
        button.PointerExited += (_, _) => LeaveAskMenu();
        return button;
    }

    private void OpenAskMenu(bool keepOpen)
    {
        ClearAskDelay();
        if (_isClosed || _closing || _dismissing || _isBusy || _canvas.IsDragging || !_canvas.Scene.Crop.HasArea ||
            !_k.Motion.Showing(_bar) || !_askButton.IsEffectivelyEnabled || !_askButton.IsEffectivelyVisible) return;
        // A click after hovering keeps the menu open. Only an explicit choice can start rendering.
        if (_askMenu is not null) { _keepAskOpen |= keepOpen; return; }
        var target = _settings.Chat;
        AssistantLabel assistant;
        ChatDestination? origin = null;
        try
        {
            // Keep the conversation behind the visible assistant name, even if two chats use it.
            if (target == ChatTarget.Current) origin = CaptureDestination();
            assistant = _assistant().For(target);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // A broken provider configuration must not turn a pointer enter into an unhandled exception.
            assistant = new(null, Of("助手不可用", "Assistant unavailable"));
        }
        var draft = !_settings.CanSend || !assistant.SupportsImages;
        var mode = draft ? Of("仅草稿", "Draft only") : Of("直接发送", "Send now");
        var destination = Prompts.Target(target);
        var caption = draft ? Of("在聊天窗口中确认后发送", "Review in chat before sending") : assistant.DisplayName;
        var chat = _k.Text(destination, 12, _k.Muted);
        chat.TextAlignment = TextAlignment.Right;
        var header = Col(3, Columns("Auto,Auto,*", 6,
            _k.Icon(draft ? Glyph.MessageCirclePlus : Glyph.Send, 14, _k.Accent),
            _k.Text(mode, 12, _k.Accent, FontWeight.SemiBold), chat), _k.Text(caption, 11.5, _k.Muted));
        header.Margin = new Thickness(9, 5, 9, 3);
        var menu = new Border { Background = Brushes.Transparent }.Named("AskMenu");
        var list = Col(1);
        Button Item(Recipe recipe)
        {
            var custom = recipe == Recipe.Custom;
            var name = Prompts.Name(recipe);
            var ink = custom ? _k.Accent : _k.Ink;
            var row = Columns("Auto,Auto,*", 9, _k.Icon(RecipeIcons.For(recipe), 16, ink),
                _k.Text(custom ? name + "…" : name, 13, ink, FontWeight.Medium));
            if (recipe == Recipe.Translate)
            {
                var language = _k.Text(Prompts.Language(_settings), 11.5, _k.Muted);
                language.TextAlignment = TextAlignment.Right;
                Grid.SetColumn(language, 2);
                row.Children.Add(language);
            }
            void Pick()
            {
                if (_askMenu == menu) Submit(EditorAction.Ask, choice: new(recipe, assistant, target, draft, origin));
            }
            var button = _k.Surface(row, name, Pick).Named("QuickAsk." + recipe);
            AutomationProperties.SetHelpText(button, custom ? Of("编辑问题", "Edit question") : $"{mode} · {destination} · {caption}");
            button.Padding = new Thickness(9, 0);
            button.Height = 32;
            button.CornerRadius = new CornerRadius(8);
            _askItems.Add((button, Pick));
            return button;
        }
        foreach (var recipe in Enum.GetValues<Recipe>())
            if (recipe != Recipe.Custom) list.Children.Add(Item(recipe));
        // Keep the action and destination visible even when a short window needs a scrolling list.
        var custom = Col(4, _k.Divider(), Item(Recipe.Custom));
        var heading = Col(4, header, _k.Divider());
        var content = Rows("Auto,*,Auto", 4, heading, Scroll(list), custom);
        var card = _k.Card(content, 14, 6, shadow: true);
        menu.Child = card;
        _askMenu = menu;
        _keepAskOpen = keepOpen;
        menu.PointerEntered += (_, _) => ClearAskDelay();
        menu.PointerExited += (_, _) => LeaveAskMenu();
        _floating.Children.Add(menu);
        PlaceAskMenu();
        if (menu.MaxHeight < 180)
        {
            // A toolbar dragged to mid-screen on a short display leaves very little room for a fixed footer.
            content.Children.Remove(custom);
            list.Children.Add(custom);
        }
        _k.Motion.Enter(card, y: 0, duration: 105);
    }

    private void PlaceAskMenu()
    {
        if (_askMenu is not { } menu || _askButton.TranslatePoint(default, _bar) is not { } anchor) return;
        // Keep this surface in the editor's native overlay. The transparent inset bridges the gap to the button.
        const double edge = 8, gap = 12;
        var left = Canvas.GetLeft(_bar) + anchor.X;
        var top = Canvas.GetTop(_bar) + anchor.Y;
        var bottom = top + _askButton.Bounds.Height;
        var above = top - edge;
        var below = ClientSize.Height - bottom - edge;
        var width = Math.Min(222, Math.Max(1, ClientSize.Width - 2 * edge));
        var right = left + _askButton.Bounds.Width;
        var roomRight = ClientSize.Width - right;
        if (Math.Max(above, below) < 180 && Math.Max(left, roomRight) >= width + gap + edge)
        {
            // Beside a manually centered toolbar a short editor can still fit the entire list.
            var toLeft = left > roomRight;
            menu.Width = width + gap;
            menu.MaxHeight = ClientSize.Height - 2 * edge;
            menu.Padding = toLeft ? new Thickness(0, 0, gap, 0) : new Thickness(gap, 0, 0, 0);
            menu.Measure(ClientSize);
            var y = Math.Clamp((top + bottom - menu.DesiredSize.Height) / 2, edge,
                Math.Max(edge, ClientSize.Height - menu.DesiredSize.Height - edge));
            Place(menu, Math.Round(toLeft ? left - menu.Width : right), Math.Round(y));
            return;
        }
        menu.Width = width;
        menu.MaxHeight = Math.Max(1, Math.Max(above, below));
        menu.Padding = new Thickness(0, gap, 0, 0);
        menu.Measure(ClientSize);
        var up = menu.DesiredSize.Height > below && above > below;
        if (up) menu.Padding = new Thickness(0, 0, 0, gap);
        var x = Math.Clamp(left + (_askButton.Bounds.Width - width) / 2, edge, Math.Max(edge, ClientSize.Width - width - edge));
        Place(menu, Math.Round(x), Math.Round(up ? top - menu.DesiredSize.Height : bottom));
    }

    private void ClearAskDelay()
    {
        _askDelay?.Dispose();
        _askDelay = null;
    }

    private void LeaveAskMenu()
    {
        ClearAskDelay();
        if (_keepAskOpen || _askMenu is null) return;
        _askDelay = DispatcherTimer.RunOnce(() =>
        {
            _askDelay = null;
            if (!_askButton.IsPointerOver && _askMenu?.IsPointerOver == false) CloseAskMenu();
        }, TimeSpan.FromMilliseconds(230));
    }

    private void DismissAskMenuOutside(object? sender, PointerPressedEventArgs e)
    {
        if (_askMenu is not { } menu || e.Source is not Visual source || source == menu || menu.IsVisualAncestorOf(source) ||
            source == _askButton || _askButton.IsVisualAncestorOf(source)) return;
        // A dismissal on the image must not start an annotation or remove the selection.
        if (source == _canvas) e.Handled = true;
        CloseAskMenu();
    }

    private void CloseAskMenu()
    {
        ClearAskDelay();
        if (_askMenu is not { } menu) return;
        _askMenu = null;
        _keepAskOpen = false;
        _askItems.Clear();
        if (!_isClosed && (menu.IsKeyboardFocusWithin || _askButton.IsFocused)) _canvas.Focus();
        _floating.Children.Remove(menu);
    }

    private bool HandleAskMenuKey(Key key, KeyModifiers modifiers)
    {
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return false;
        if (_askMenu is null)
        {
            if (!_askButton.IsFocused || modifiers != KeyModifiers.None || key is not (Key.Enter or Key.Space or Key.Down or Key.Up)) return false;
            OpenAskMenu(true);
            if (_askMenu is null || key is Key.Enter or Key.Space) return true;
        }
        if (key == Key.Escape) { CloseAskMenu(); return true; }
        // Hover alone never redirects canvas keys. In particular, key repeat on Space must only pan.
        var navigating = _keepAskOpen || _askMenu.IsKeyboardFocusWithin;
        var supported = modifiers == KeyModifiers.None || key == Key.Tab && modifiers == KeyModifiers.Shift;
        if (!navigating || !supported || key is not (Key.Down or Key.Up or Key.Home or Key.End or Key.Tab or Key.Enter or Key.Space))
        {
            CloseAskMenu();
            return false;
        }
        ClearAskDelay();
        _keepAskOpen = true;
        var index = _askItems.FindIndex(item => item.Button.IsFocused);
        if (key is Key.Enter or Key.Space)
        {
            if (index >= 0) _askItems[index].Pick();
            return true;
        }
        var count = _askItems.Count;
        var backward = key == Key.Up || modifiers == KeyModifiers.Shift;
        var next = key switch
        {
            Key.Home => 0,
            Key.End => count - 1,
            _ when backward => index <= 0 ? count - 1 : index - 1,
            _ => (index + 1) % count
        };
        var button = _askItems[next].Button;
        button.Focus(NavigationMethod.Tab);
        button.BringIntoView();
        return true;
    }
}
