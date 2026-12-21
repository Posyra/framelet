using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Posyra.Framelet.Core;
using Posyra.Framelet.Ui;
using static Posyra.Framelet.Ui.Kit;
using static Posyra.Framelet.Core.Tr;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

internal static class ClipboardActions
{
    public static string ClearLabel => Of("清空普通历史，保留收藏", "Clear history and keep favorites");

    public static string RemoveLabel(bool starred) => starred
        ? Of("移除记录并删除本机收藏", "Remove entry and delete saved copy")
        : Of("移除这条记录", "Remove this entry");

    public static Button StarButton(Kit kit, bool starred, Action toggle, bool inPicker)
    {
        var tip = starred ? Of("取消收藏并删除本机副本", "Unstar and delete saved copy") :
            Of("收藏到本机，重启后保留", "Save to favorites on this device");
        if (inPicker) tip += OperatingSystem.IsMacOS() ? "  ⌘S" : "  Ctrl+S";
        var icon = kit.Icon(Glyph.Star, inPicker ? 15 : 16, starred ? kit.Accent : kit.Ink);
        icon.IsFilled = starred;
        return kit.Button(null, null, tip, toggle, starred ? Tone.Accent : Tone.Plain, inPicker ? 28 : 30, symbol: icon);
    }
}

internal sealed partial class ClipboardBrowser
{
    private static string Title(Clip entry) => entry.Text is null ? Of("图片", "Image") + "  ·  " + entry.Dimensions : entry.Preview;
    private static string Shortcut(int index) => (OperatingSystem.IsMacOS() ? "⌘" : "Ctrl+") + (index + 1);

    private Control Actions(Clip entry, int index)
    {
        var star = StarButton(entry).Named("Star." + index);
        var copy = _k.Button(Glyph.Copy, null, Of("仅复制", "Copy only"), () => Pick(entry, ClipAction.Copy), height: 28, iconSize: 15).Named("CopyHistory." + index);
        var remove = _k.Button(Glyph.X, null, ClipboardActions.RemoveLabel(_shelf.History.IsStarred(entry)), () => _shelf.Forget(entry), height: 28, iconSize: 15)
            .Named("RemoveHistory." + index);
        return Row(0, star, copy, remove);
    }

    private Button RowButton(Clip entry, int index, Control content)
    {
        var select = _k.Surface(content, Title(entry), () => Pick(entry, _action), index == _active ? Tone.Accent : Tone.Plain)
            .Named("HistoryRow." + index);
        _rows.Add(select);
        return select;
    }

    private Control QuickRow(Clip entry, int index)
    {
        var compact = _settings.IsCompactClipboard;
        var title = _k.Text(Title(entry), compact ? 12.5 : 13, _k.Ink, FontWeight.Normal);
        var tail = Row(5);
        if (_shelf.History.IsStarred(entry))
        {
            var favorite = _k.Icon(Glyph.Star, 13, _k.Accent);
            favorite.IsFilled = true;
            tail.Children.Add(favorite);
        }
        tail.Children.Add(_k.Text(index < 9 ? Shortcut(index) : entry.Time.LocalDateTime.ToString("t"), 11, _k.Muted, FontWeight.Medium));
        tail.VerticalAlignment = VerticalAlignment.Center;
        var content = Columns("Auto,*,Auto", 9, Thumbnail(entry, compact ? 20 : 24), title, tail);
        var select = RowButton(entry, index, content);
        select.Height = compact ? 29 : 34;
        select.Padding = new Thickness(6, 0, 9, 0);
        select.CornerRadius = new CornerRadius(9);
        // These three controls are invisible until the pointer or keyboard enters a row.
        // Build them only on first use, then keep them alive for subsequent focus changes.
        Control? actions = null;
        _k.Motion.Fade(tail, 75);
        var row = new Panel { Children = { select } };
        EnableImageHover(row, entry);
        row.PropertyChanged += (_, change) =>
        {
            if (change.Property != InputElement.IsPointerOverProperty && change.Property != InputElement.IsKeyboardFocusWithinProperty) return;
            var visible = row.IsPointerOver || row.IsKeyboardFocusWithin;
            if (actions is null)
            {
                if (!visible) return;
                actions = Actions(entry, index);
                actions.HorizontalAlignment = HorizontalAlignment.Right;
                actions.VerticalAlignment = VerticalAlignment.Center;
                actions.Margin = new Thickness(0, 0, 3, 0);
                actions.Opacity = 0;
                _k.Motion.Fade(actions, 85);
                row.Children.Add(actions);
            }
            actions.IsHitTestVisible = visible;
            actions.Opacity = visible ? 1 : 0;
            tail.Opacity = visible ? 0 : 1;
            tail.MinWidth = visible ? 79 : 0;
        };
        return row;
    }

    private Control DetailedRow(Clip entry, int index)
    {
        var compact = _settings.IsCompactClipboard;
        var description = entry.Kind switch
        {
            ClipKind.Image => "PNG",
            ClipKind.Color => Pixels.Rgb(entry.Color),
            _ => Of($"{entry.Text?.Length} 字符", $"{entry.Text?.Length} characters")
        };
        var line = _k.Text(Title(entry), 13.5, _k.Ink, FontWeight.Medium);
        var body = compact ? Col(0, line) : Col(4, line, _k.Text($"{description}   ·   {entry.Time.LocalDateTime:t}", 11.5, _k.Muted));
        var number = index < 9 ? _k.Keycap(Shortcut(index)) : new Border();
        var select = RowButton(entry, index, Columns("Auto,*,Auto", 10, Thumbnail(entry, compact ? 29 : 41), body, number));
        select.Padding = new Thickness(8, 6);
        var row = Columns("*,Auto", 1, select, Actions(entry, index));
        EnableImageHover(row, entry);
        return row;
    }

    private Border Thumbnail(Clip entry, int size)
    {
        var thumbnail = new Border
        {
            Width = size + (entry.Kind == ClipKind.Image && !_small ? 10 : 0), Height = size,
            Background = _k.Sky.Tint, CornerRadius = new CornerRadius(size <= 24 ? 6 : 9), ClipToBounds = true,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (entry.Kind == ClipKind.Color)
        {
            thumbnail.Background = Brush(entry.Color);
            thumbnail.BorderThickness = new Thickness(1);
            thumbnail.BorderBrush = _k.Line;
        }
        else if (entry.Thumbnail is { } bytes)
        {
            if (!_thumbnails.TryGetValue(entry.Id, out var bitmap))
            {
                using var stream = new MemoryStream(bytes, false);
                // Bound the longer edge even for very tall scrolling captures.
                bitmap = Math.Max(entry.Width, entry.Height) <= 108 ? new Bitmap(stream) :
                    entry.Width >= entry.Height ? Bitmap.DecodeToWidth(stream, 108) : Bitmap.DecodeToHeight(stream, 108);
                _thumbnails.Add(entry.Id, bitmap);
            }
            thumbnail.Child = new Image { Source = bitmap, Stretch = Stretch.UniformToFill }.Named("HistoryThumbnail");
        }
        else thumbnail.Child = _k.Icon(Glyph.AlignLeft, size <= 24 ? 15 : 18, _k.Sky.Ink);
        return thumbnail;
    }
}
