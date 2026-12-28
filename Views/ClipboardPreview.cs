using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Posyra.Framelet.Core;
using Posyra.Framelet.Ui;
using static Posyra.Framelet.Ui.Kit;
using static Posyra.Framelet.Core.Tr;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

internal sealed partial class ClipboardBrowser
{
    private readonly Button _favorites, _look;
    private readonly Border _preview = new Border { IsVisible = false, ClipToBounds = true }.Named("HistoryPreview");
    public Task PreviewReady { get; private set; } = Task.CompletedTask;
    private int _generation;
    private Bitmap? _large;
    private bool _onlyStars, _showLook;

    private void ToggleFavorites()
    {
        if (_isConfirming) { _isConfirming = false; UpdateActions(); }
        _onlyStars = !_onlyStars;
        _k.Motion.Enter(_showLook ? _preview : _scroll, y: 3, duration: 130);
        _k.SetTone(_favorites, _onlyStars ? Tone.Accent : Tone.Plain);
        Refresh(true);
        UpdateFooter();
        FocusQuery();
    }

    private void Star(Clip clip)
    {
        _shelf.ToggleStar(clip);
        FocusQuery();
    }

    private Button StarButton(Clip clip) => ClipboardActions.StarButton(_k, _shelf.History.IsStarred(clip), () => Star(clip), true);

    private void ToggleLook()
    {
        HideHover();
        _navigated = true;
        _showLook = !_showLook;
        UpdateLook();
        UpdateFooter();
        if (!_showLook && _active < _rows.Count) _rows[_active].BringIntoView();
        _k.Motion.Enter(_footer, y: 2, duration: 120);
        FocusQuery();
    }

    private void Move(int delta)
    {
        if (_results.Length == 0) return;
        _navigated = true;
        _k.SetTone(_rows[_active], Tone.Plain);
        _active = Math.Clamp(_active + delta, 0, _results.Length - 1);
        if (_active >= _shown) AddRows(_active + 18);
        _k.SetTone(_rows[_active], Tone.Accent);
        if (_showLook)
        {
            UpdateLook();
            if (_preview.Child is Grid content && content.Children.Count > 1)
                _k.Motion.Enter(content.Children[1], y: delta > 0 ? 5 : -5, duration: 140);
        }
        else _rows[_active].BringIntoView();
    }

    private void ReleaseLook()
    {
        _generation++;
        _preview.Child = null;
        _large?.Dispose();
        _large = null;
    }

    private void UpdateLook()
    {
        _look.IsEnabled = _results.Length > 0;
        _showLook &= _look.IsEnabled;
        _k.Motion.Present(_scroll, !_showLook, y: 3, scale: .99, duration: 142);
        _k.SetTone(_look, _showLook ? Tone.Accent : Tone.Plain);
        if (!_showLook)
        {
            if (_k.Motion.Showing(_preview))
            {
                _generation++;
                _k.Motion.Exit(_preview, () => { _preview.IsVisible = false; ReleaseLook(); }, y: 3, duration: 95);
            }
            return;
        }
        ReleaseLook();
        _k.Motion.Present(_preview, true, y: 3, scale: .98, duration: 164);
        var item = _results[_active];
        var back = _k.Button(Glyph.ArrowLeft, null, Of("返回列表  Esc", "Back to list  Esc"), ToggleLook, height: 28).Named("BackToList");
        var label = _k.Text($"{_active + 1} / {_results.Length}    ·    {KindName(item.Kind)}    ·    {item.Time.LocalDateTime:t}", 12, _k.Muted);
        var up = _k.Button(Glyph.ChevronUp, null, Of("上一条  ↑", "Previous  ↑"), () => Move(-1), height: 28);
        var down = _k.Button(Glyph.ChevronDown, null, Of("下一条  ↓", "Next  ↓"), () => Move(1), height: 28);
        up.IsEnabled = _active > 0;
        down.IsEnabled = _active + 1 < _results.Length;
        var head = Columns("Auto,*,Auto,Auto,Auto", 4, back, label, StarButton(item).Named("PreviewStar"), up, down);
        Control body;
        if (item.Thumbnail is { } bytes)
        {
            // Instant thumbnail, followed by a sharper preview only after navigation settles.
            using var stream = new MemoryStream(bytes, false);
            _large = new Bitmap(stream);
            var picture = new Image { Source = _large, Stretch = Stretch.Uniform }.Named("LookPicture");
            body = picture;
            if (Math.Max(item.Width, item.Height) > 360)
                PreviewReady = RefineAsync(PreviewReady, item, picture, _generation);
        }
        else if (item.Kind == ClipKind.Color)
        {
            var ink = Brush(LabelLayout.Contrast(item.Color));
            var texts = Col(5, _k.Text(Pixels.Hex(item.Color), 34, ink, FontWeight.SemiBold), _k.Text(Pixels.Rgb(item.Color), 15, ink));
            texts.HorizontalAlignment = HorizontalAlignment.Center;
            texts.VerticalAlignment = VerticalAlignment.Center;
            body = new Border { Child = texts, Background = Brush(item.Color) }.Named("LookSwatch");
        }
        else
        {
            var text = item.Text ?? "";
            if (text.Length > 8000)
            {
                text = text[..(char.IsHighSurrogate(text[7999]) ? 7999 : 8000)] +
                    Of("\n\n… 预览已截短，选择时将使用全文。", "\n\n… Preview shortened. Selecting it uses the full text.");
            }
            body = Scroll(_k.Text(text, 15, wrap: true).Margin(14, 12).Named("LookText"));
        }
        var card = new Border { Background = _k.Raised, CornerRadius = new CornerRadius(11), ClipToBounds = true, Child = body };
        var info = item.Kind == ClipKind.Image ? item.Dimensions + " px" : Of($"{item.Text?.Length} 字符", $"{item.Text?.Length} characters");
        var pin = _action == ClipAction.Pin;
        var attach = _action == ClipAction.Attach;
        var use = _k.Button(attach ? Glyph.Paperclip : pin ? Glyph.Pin : Glyph.Clipboard,
            attach ? Of("附加", "Attach") : pin ? Of("贴图", "Pin") : Of("粘贴", "Paste"), Of("使用所选内容  ↵", "Use this item  ↵"),
            () => Pick(item, _action), Tone.Solid).Named("LookChoose");
        var copy = _k.Button(Glyph.Copy, null, Of("仅复制", "Copy only"), () => Pick(item, ClipAction.Copy), Tone.Soft);
        var footer = Columns("*,Auto,Auto", 6, _k.Text(info, 12, _k.Muted), copy, use);
        _preview.Child = Rows("Auto,*,Auto", 8, head, card, footer);
    }

    private async Task RefineAsync(Task previous, Clip item, Image picture, int generation, Popup? hover = null)
    {
        // Serial decoding bounds transient memory during key-repeat. Stale requests never
        // publish, even if a new selection is made while a native decoder is running.
        await Task.WhenAll(previous, Task.Delay(65));
        bool Current() => !_isDisposed && _generation == generation && (hover is null ? _showLook : hover == _hover && hover.IsOpen);
        if (!Current()) return;
        try
        {
            if (item.PagePreview is null) item = await _shelf.OriginalAsync(item, CancellationToken.None);
            if (!Current() || (item.PagePreview ?? item.Png) is not { } bytes) return;
            var bitmap = await Task.Run(() =>
            {
                using var stream = new MemoryStream(bytes, false);
                var side = Math.Max(item.Width, item.Height);
                var limit = hover is null ? 1280 : 960;
                if (side <= limit) return new Bitmap(stream);
                return item.Width >= item.Height ? Bitmap.DecodeToWidth(stream, limit) : Bitmap.DecodeToHeight(stream, limit);
            });
            if (!Current()) { bitmap.Dispose(); return; }
            picture.Source = bitmap;
            if (hover is null) { _large?.Dispose(); _large = bitmap; }
            else { _hoverBitmap?.Dispose(); _hoverBitmap = bitmap; }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The original preview remains usable when a platform decoder cannot scale a PNG.
        }
    }
}
