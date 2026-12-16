using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Everywhere.I18N;
using Everywhere.Interop;
using Everywhere.Modding.Testing;
using Microsoft.Extensions.DependencyInjection;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Views;
using Posyra.Framelet.Ui;
using SkiaSharp;
using static Posyra.Framelet.Proof.PickerChecks;
using static Posyra.Framelet.Proof.AppearanceChecks;

namespace Posyra.Framelet.Proof;

internal static class PinChecks
{
    public static async Task RunAsync(IModTestContext host, string output, Action<bool, string> check)
    {
        var area = new PixelRect(-1920, -225, 1920, 1080);
        var nearEdge = new FloatingPlacement(area, 1.5, new PixelPoint(-1, 854), null);
        var pos = nearEdge.Locate(530, 600);
        check(pos.X >= area.X && pos.Y >= area.Y && pos.X + 795 < 0 && pos.Y + 900 < area.Bottom,
            "the history popup flips away from a lower-right cursor on a negative-origin 150% display");
        var retina = new FloatingPlacement(area, 1, null, new PixelRect(-1300, 95, 400, 250));
        check(retina.PinScale(800, 500, 100) == .5 && retina.Locate(402, 252) == new PixelPoint(-1301, 94),
            "an 800 by 500 Retina crop returns to its original 400 by 250 desktop footprint");
        var region = new Region(area, new(0, 0, 3840, 2160), new(1240, 640, 800, 500));
        var decorated = retina with { Selection = region.PinBounds(872, 572) };
        check(decorated.PinScale(872, 572, 100) == .5 && decorated.Locate(438, 288) == new PixelPoint(-1319, 76) &&
            region.ScreenSelection == retina.Selection && region.PinBounds(800, 500) == retina.Selection,
            "Retina pin margins grow outwards while the raw repeat-capture bounds and original image scale stay fixed");
        var scaled = new Region(area, new(0, 0, 1920, 1080), new(620, 320, 400, 250));
        var halo = retina with { Density = 1.25, Selection = scaled.PinBounds(440, 290) };
        check(halo.PinScale(440, 290, 100) == .8 && halo.Locate(352, 232) == new PixelPoint(-1320, 75),
            "a shadowed pin at Windows 125 percent scaling retains the selection's desktop coordinates");
        var win = retina with { Density = 1.25 };
        check(win.PinScale(400, 250, 100) == .8 && win.Locate(320, 200) == new PixelPoint(-1300, 95),
            "the selection remains aligned on a Windows display scaled to 125 percent");
        check(nearEdge.Locate(3000, 2300) == area.Position, "oversized windows retain a reachable top-left corner");
        var original = LocaleManager.CurrentLocale;
        using var bitmap = Pixels.Decode(await File.ReadAllBytesAsync("tests/fixtures/coast.png"));
        using var small = Pixels.Shrink(bitmap, 660);
        var clip = Clip.Picture(small);
        try
        {
            foreach (var chinese in new[] { false, true })
            {
                LocaleManager.CurrentLocale = chinese ? LocaleName.ZhHans : LocaleName.En;
                var settings = new FrameletSettings { PinLimit = 3, Motion = MotionChoice.Full, Theme = chinese ? ThemeChoice.Dark : ThemeChoice.Light };
                using var board = new PinBoard(settings, host.Services.GetRequiredService<IWindowHelper>());
                var action = (PinAction?)null;
                board.Requested += (_, request) => action = request;
                var pin = await board.AddAsync(clip, default);
                await SettleAsync(host, pin);
                var surface = Find<Border>(pin, "PinSurface");
                await AppearanceChecks.UntilAsync(host, () => surface.Opacity == 1 && surface.RenderTransform?.Value.IsIdentity != false);
                pin.Hide();
                pin.Show();
                check(surface.Opacity == 1 && surface.RenderTransform?.Value.IsIdentity != false,
                    "a temporary capture hide/show does not replay the pin entrance");
                pin.MouseMove(new Point(120, 135));
                await SettleAsync(host, pin);
                var more = Find<Button>(pin, "PinMore");
                check(pin.IsVisible && pin.Topmost && more.IsEffectivelyVisible, "pin opens independently on top with contextual controls");
                await Task.Delay(180);
                Renders.Save(surface, output, chinese ? "pin-toolbar.zh-Hans" : "pin-toolbar");
                Click(pin, more);
                await SettleAsync(host, pin);
                await Task.Delay(195);
                Renders.Save(surface, output, chinese ? "pin.zh-Hans" : "pin");
                Renders.Save(surface, output, chinese ? "pin-high.zh-Hans" : "pin-high", 2);
                using var doubleScale = Pixels.Decode(await File.ReadAllBytesAsync(Path.Combine(output, chinese ? "pin-high.zh-Hans.png" : "pin-high.png")));
                var contrasting = 0;
                var dimensions = Find<TextBlock>(pin, "PinDimensions");
                var pixel = dimensions.TranslatePoint(default, surface) ?? throw new InvalidOperationException();
                for (var y = (int)(pixel.Y * 2); y < (pixel.Y + dimensions.Bounds.Height) * 2; y++)
                    for (var x = (int)(pixel.X * 2); x < (pixel.X + dimensions.Bounds.Width) * 2; x++)
                    {
                        var colorSample = doubleScale.GetPixel(x, y);
                        if (chinese ? colorSample.Red > 160 : colorSample.Red < 120) contrasting++;
                    }
                check(contrasting > 50, "2x menu labels are painted inside the pin, not beyond its border");
                var saveButton = Find<Button>(pin, "PinAction.S");
                var savePosition = saveButton.TranslatePoint(default, surface);
                check(savePosition is { Y: > 100 } && savePosition.Value.Y + saveButton.Bounds.Height < surface.Bounds.Height,
                    "the redesigned pin menu keeps Quick save above the bottom edge");
                var opacity = Find<Slider>(pin, "Opacity");
                opacity.Value = 15;
                check(Math.Abs(pin.ImageOpacity - .15) < .01 && pin.Opacity == 1 && Find<Border>(pin, "PinMenu").Opacity == 1 &&
                    (await pin.GetImageAsync(default)).Id == clip.Id, "the opacity slider leaves controls legible and preserves the original image");
                opacity.Value = 100;
                KeyPress(pin, Key.Escape);
                KeyPress(pin, Key.D2);
                await SettleAsync(host, pin);
                var rotated = await pin.GetImageAsync(default);
                await UntilAsync(host, () => !pin.Moving);
                using var rotatedBitmap = rotated.Open(22);
                check(pin.Turns == 1 && pin.Height > pin.Width && rotated.Width == small.Height &&
                    rotatedBitmap.GetPixel(small.Height - 1, 0) == small.GetPixel(0, 0), "pin rotation swaps geometry and transforms the exported pixels");
                KeyPress(pin, Key.D3);
                KeyPress(pin, Key.D4);
                KeyPress(pin, Key.OemOpenBrackets);
                KeyPress(pin, Key.OemPlus);
                check(pin.IsFlippedX && pin.IsFlippedY && pin.ImageOpacity < 1, "pin supports both mirrors and adjustable opacity");
                KeyPress(pin, Key.D0);
                await UntilAsync(host, () => !pin.Moving);
                var initial = pin.Width;
                var origin = pin.Position;
                var intermediate = false;
                void Changed(object? sender, SizeChangedEventArgs e)
                {
                    if (e.NewSize.Width < initial && e.NewSize.Width > 157) intermediate = true;
                }
                pin.SizeChanged += Changed;
                KeyPress(pin, Key.M);
                check(pin.IsThumbnail && pin.Moving && pin.Width == initial, "thumbnail changes its command state without teleporting native bounds");
                await UntilAsync(host, () => !pin.Moving);
                pin.SizeChanged -= Changed;
                check(intermediate && pin.Width <= 157 && pin.Width < initial, "thumbnail runs through intermediate native window sizes");
                await SettleAsync(host, pin);
                pin.MouseDown(new Point(16, 25), MouseButton.Right);
                pin.MouseUp(new Point(16, 25), MouseButton.Right);
                await SettleAsync(host, pin);
                check(Find<Avalonia.Controls.Primitives.Popup>(pin, "SmallPinMenu").IsOpen, "small pins show the full menu outside the image");
                KeyPress(pin, Key.Escape);
                check(pin.IsVisible && !Find<Avalonia.Controls.Primitives.Popup>(pin, "SmallPinMenu").IsOpen, "Escape dismisses the external menu without closing the pin");
                KeyPress(pin, Key.M);
                await UntilAsync(host, () => !pin.Moving);
                check(!pin.IsThumbnail && pin.Width == initial && (await pin.GetImageAsync(default)).Id == clip.Id &&
                    Math.Abs(pin.Position.X - origin.X) <= 1 && Math.Abs(pin.Position.Y - origin.Y) <= 1,
                    "restore preserves full-resolution original and desktop anchor");
                KeyPress(pin, Key.M);
                await Task.Delay(46);
                KeyPress(pin, Key.M);
                KeyPress(pin, Key.D2);
                var transformed = await pin.GetImageAsync(default);
                KeyPress(pin, Key.D0);
                await UntilAsync(host, () => !pin.Moving);
                check(transformed.Height == small.Width && pin.Width == initial && pin.Turns == 0 && !pin.IsThumbnail,
                    "reversing a thumbnail then rotating and resetting exports the requested pose and cancels obsolete resize callbacks");
                KeyPress(pin, Key.Space);
                check(action == PinAction.Edit, "Space routes the visible image to the annotation editor");
                KeyPress(pin, Key.A);
                check(action == PinAction.Ask, "a pin has an independent route to ask with its image");
                var note = await board.AddAsync(Clip.Plain("Last train 18:20"), default);
                var color = await board.AddAsync(Clip.Plain("#336A5B"), default);
                check(note.Original.Kind == ClipKind.Text && color.Original.Kind == ClipKind.Color && board.Pins.Count == 3, "text, swatch and image pins coexist");
                try { await board.AddAsync(clip, default); check(false, "pin limit"); }
                catch (UserNotice) { check(board.Pins.Count == 3, "pin limit refuses a new image without evicting references"); }
                board.ToggleAll();
                check(board.Pins.All(p => p.IsHidden && p.IsVisible), "logical hiding starts before the native pins finish fading");
                board.ToggleAll();
                await Task.Delay(245);
                check(board.Pins.All(p => !p.IsHidden && p.IsVisible), "a quick second shortcut cancels every pending hide");
                board.ToggleAll();
                await UntilAsync(host, () => board.Pins.All(p => !p.IsVisible));
                check(board.Pins.Count == 3, "hide all retains references");
                board.ToggleAll();
                await UntilAsync(host, () => surface.Opacity == 1 && surface.IsHitTestVisible);
                pin.SetThrough(true);
                board.ToggleAll();
                check(board.Pins.All(p => p.IsVisible && !p.IsThrough), "global restore recovers even a click-through pin");
                KeyPress(note, Key.Escape);
                check(note.IsDismissing && note.IsVisible, "Escape starts a graceful pin exit");
                await UntilAsync(host, () => note.IsClosed);
                pin.ToggleThumbnail();
                board.CloseAll();
                check(!pin.Moving && board.Pins.Count == 0 && pin.IsClosed && note.IsClosed && color.IsClosed, "closing all releases every pin, including hidden windows");
            }
        }
        finally { LocaleManager.CurrentLocale = original; }
    }
}
