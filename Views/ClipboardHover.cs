using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Posyra.Framelet.Core;
using Posyra.Framelet.Ui;
using static Posyra.Framelet.Core.Tr;
using static Posyra.Framelet.Ui.Kit;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

internal sealed partial class ClipboardBrowser
{
    private IDisposable? _hoverDelay;
    private Control? _hoverRow;
    private Popup? _hover;
    private Bitmap? _hoverBitmap;

    private void EnableImageHover(Control row, Clip item)
    {
        if (item.Thumbnail is null) return;
        row.PointerEntered += (_, args) =>
        {
            if (_isDisposed || _showLook || args.Pointer.Type == PointerType.Touch ||
                args.GetCurrentPoint(row).Properties.IsLeftButtonPressed) return;
            HideHover();
            _hoverRow = row;
            _hoverDelay = DispatcherTimer.RunOnce(() =>
            {
                _hoverDelay = null;
                if (_hoverRow == row && row.IsPointerOver && row.IsEffectivelyVisible && row.IsAttachedToVisualTree() &&
                    TopLevel.GetTopLevel(row) is Window { IsVisible: true } owner) ShowHover(owner, row, item);
            }, TimeSpan.FromMilliseconds(165));
        };
        row.PointerExited += (_, _) => { if (_hoverRow == row) HideHover(); };
        row.DetachedFromVisualTree += (_, _) => { if (_hoverRow == row) HideHover(); };
    }

    private void ShowHover(Window owner, Control row, Clip item)
    {
        if (_isDisposed || _showLook || item.Thumbnail is null || row.TranslatePoint(default, this) is not { } origin) return;
        // Prefer the roomier side of the picker. Native popup constraints handle the screen edge,
        // display scaling and a picker that straddles two screens. Never take input from search.
        var anchor = row.PointToScreen(new Rect(row.Bounds.Size).Center);
        var placement = FloatingPlacement.Choose(owner.Screens, Services.FloatingPosition.Display, anchor);
        var left = (owner.Position.X - placement.Work.X) / placement.Density;
        var right = (placement.Work.Right - owner.Position.X) / placement.Density - owner.ClientSize.Width;
        var width = Math.Clamp(Math.Max(left, right) - 54, 186, 452);
        var height = Math.Clamp(placement.Work.Height / placement.Density - 96, 158, 442);
        var scale = Math.Min(width / item.Width, height / item.Height);
        var image = new Image { Stretch = Stretch.Uniform }.Named("HoverImage");
        var body = new Border
        {
            Child = image,
            CornerRadius = new CornerRadius(9), Background = _k.Raised, ClipToBounds = true
        };
        var caption = Columns("Auto,*,Auto", 6, _k.Icon(Glyph.Photo, 14, _k.Muted),
            _k.Text(item.Dimensions + " px", 11.5, _k.Muted, FontWeight.Medium),
            _k.Text(Of("F4  预览", "F4  Preview"), 11, _k.Muted));
        caption.Margin = new Thickness(3, 0, 3, 1);
        var card = _k.Card(Rows("*,Auto", 8, body, caption), 15, 9).Named("HoverPreview");
        card.Width = Math.Max(184, Math.Round(item.Width * scale)) + 20;
        card.Height = Math.Max(100, Math.Round(item.Height * scale)) + 47;
        card.IsHitTestVisible = false;
        try
        {
            // The small, already bounded thumbnail paints immediately. Decode a sharper image only
            // for a settled row. A scrolling capture always uses its bounded page preview.
            using var stream = new MemoryStream(item.Thumbnail, false);
            image.Source = _hoverBitmap = new Bitmap(stream);
            var popup = _hover = new Popup
            {
                Child = card, PlacementTarget = this, TakesFocusFromNativeControl = false,
                IsHitTestVisible = false, IsLightDismissEnabled = false,
                Placement = right >= left ? PlacementMode.Right : PlacementMode.Left,
                PlacementRect = new Rect(-19, origin.Y, Bounds.Width + 38, row.Bounds.Height),
                PlacementConstraintAdjustment = PopupPositionerConstraintAdjustment.FlipX |
                    PopupPositionerConstraintAdjustment.SlideX | PopupPositionerConstraintAdjustment.SlideY
            };
            ((ISetLogicalParent)popup).SetParent(this);
            popup.IsOpen = true;
            _k.Motion.Enter(card, y: 2, scale: .99, duration: 110);
            if (Math.Max(item.Width, item.Height) > 360)
                PreviewReady = RefineAsync(PreviewReady, item, image, _generation, popup);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // An unavailable popup or decoder must not interfere with selecting or pasting.
            HideHover();
        }
    }

    public void HideHover()
    {
        _hoverDelay?.Dispose();
        _hoverDelay = null;
        _hoverRow = null;
        var popup = _hover;
        _hover = null;
        if (popup is not null)
        {
            popup.IsOpen = false;
            popup.Child = null;
            popup.PlacementTarget = null;
            ((ISetLogicalParent)popup).SetParent(null);
        }
        _hoverBitmap?.Dispose();
        _hoverBitmap = null;
    }
}
