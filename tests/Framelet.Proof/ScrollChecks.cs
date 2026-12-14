using Avalonia;
using Avalonia.Controls;
using Everywhere.Interop;
using Everywhere.Modding.Testing;
using Microsoft.Extensions.DependencyInjection;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Views;
using SkiaSharp;
using static Posyra.Framelet.Proof.PickerChecks;

namespace Posyra.Framelet.Proof;

internal static class ScrollChecks
{
    public static async Task RunAsync(IModTestContext host, Action<bool, string> check)
    {
        var desktop = new PixelRect(-1920, -130, 1920, 1080);
        var image = new Box(0, 0, 3840, 2160);
        var screen = new PixelRect(-1831, 96, 307, 520);
        var area = Region.ToSource(desktop, image, screen);
        check(area == new Box(178, 452, 614, 1040) && new Region(desktop, image, area).ScreenSelection == screen,
            "negative display origins and Retina backing pixels round-trip");
        var clipped = Region.ToSource(desktop, image, new PixelRect(-10, -140, 100, 70));
        check(clipped == new Box(3820, 0, 20, 120), "window hints are clipped to the active display");
        var settings = new FrameletSettings { ScrollInterval = 300, MaxScrollFrames = 6 };
        var canceled = false;
        var countdown = new Feedback(settings, host.Services.GetRequiredService<IWindowHelper>(), "3", false, () => canceled = true);
        countdown.Show();
        try
        {
            countdown.SetMessage("2");
            await SettleAsync(host, countdown);
            check(!countdown.ShowActivated && Find<TextBlock>(countdown, "FeedbackText").Text == "2", "countdown updates without taking foreground focus");
            Click(countdown, Find<Button>(countdown, "AbortCountdown"));
            check(canceled, "the countdown can be canceled during its opening transition");
        }
        finally { countdown.Close(); }
        var first = PixelChecks.Pattern(310, 250);
        var region = new Region(new PixelRect(0, 0, 1280, 720), new Box(0, 0, 1280, 720), new Box(10, 70, 310, 250));
        var events = 0;
        var controls = new ScrollWindow(first, region, settings, host.Services.GetRequiredService<IWindowHelper>(), _ =>
        {
            events++;
            return Task.FromResult(PixelChecks.Pattern(310, 250, events == 1 ? 60 : 135));
        }, 1, default);
        controls.Show();
        try
        {
            await SettleAsync(host, controls);
            Click(controls, Find<Button>(controls, "PauseScroll"));
            await Task.Delay(370);
            check(events == 0, "paused scroll control never requests a frame");
            Click(controls, Find<Button>(controls, "PauseScroll"));
            for (var n = 0; n < 40 && events < 2; n++) await Task.Delay(65);
            await Task.Delay(100);
            Click(controls, Find<Button>(controls, "FinishScroll"));
            using var assembled = await controls.Completion.WaitAsync(TimeSpan.FromSeconds(3));
            using var reference = PixelChecks.Pattern(310, 385);
            check(assembled is { Height: 385 } && assembled.GetPixelSpan().SequenceEqual(reference.GetPixelSpan()),
                "the scrolling window samples, aligns, stops and returns a complete image for editing");
        }
        finally { if (controls.IsVisible) controls.Close(); }
        await ManualAsync(host, settings, check);
        using var cancel = new CancellationTokenSource();
        var second = new ScrollWindow(PixelChecks.Pattern(310, 250), region, settings, host.Services.GetRequiredService<IWindowHelper>(),
            _ => throw new InvalidOperationException("Canceled capture must not request another frame."), 1, cancel.Token);
        second.Show();
        cancel.Cancel();
        check(await second.Completion.WaitAsync(TimeSpan.FromSeconds(3)) is null && !second.IsVisible, "cancellation releases a scroll session without exporting pixels");
    }

    private static async Task ManualAsync(IModTestContext host, FrameletSettings settings, Action<bool, string> check)
    {
        var attempts = 0;
        var manual = new ScrollWindow(PixelChecks.Pattern(310, 250), null, settings, host.Services.GetRequiredService<IWindowHelper>(),
            _ => throw new InvalidOperationException("Manual mode must not sample the desktop."), 1, default, _ =>
            {
                attempts++;
                return Task.FromResult<SKBitmap?>(attempts switch
                {
                    1 => throw new InvalidOperationException("Transient failure"),
                    2 => PixelChecks.Pattern(310, 250, 1200),
                    _ => PixelChecks.Pattern(310, 250, 82)
                });
            });
        manual.Show();
        async Task Wait(Func<bool> done)
        {
            for (var i = 0; i < 100 && !done(); i++) { await Task.Delay(25); await host.DrainUIAsync(); }
            manual.UpdateLayout();
        }
        try
        {
            await SettleAsync(host, manual);
            await Task.Delay(400);
            check(attempts == 0 && !Find<Button>(manual, "PauseScroll").IsVisible, "manual-only desktops do not invoke the system picker on a timer");
            var capture = Find<Button>(manual, "ScrollNext");
            Click(manual, capture);
            await Wait(() => attempts == 1 && manual.IsVisible && capture.IsEnabled);
            check(manual.IsVisible && !manual.Completion.IsCompleted, "a transient capture failure keeps the original frame and allows retry");
            Click(manual, capture);
            var review = Find<Button>(manual, "ReviewScroll");
            await Wait(() => attempts == 2 && manual.IsVisible && review.IsEnabled);
            Click(manual, review);
            await SettleAsync(host, manual);
            var slider = Find<Slider>(manual, "ScrollDistance");
            slider.Value = 103;
            await Task.Delay(250);
            check(manual.Height > 290 && slider.IsEffectivelyVisible && !Find<Button>(manual, "FinishScroll").IsEnabled,
                "ambiguous frames open a live manual seam preview without advancing the output");
            Click(manual, Find<Button>(manual, "AcceptSeam"));
            var undo = Find<Button>(manual, "UndoScroll");
            await Wait(() => undo.IsEnabled);
            var summary = Find<TextBlock>(manual, "ScrollSummary");
            check(summary.Text?.Contains("353") == true, "manual seam commits exactly the requested number of pixels");
            Click(manual, undo);
            check(summary.Text?.Contains("250") == true && !undo.IsEnabled, "undo restores the preceding complete viewport");
            Click(manual, capture);
            await Wait(() => attempts == 3 && manual.IsVisible && undo.IsEnabled);
            Click(manual, Find<Button>(manual, "FinishScroll"));
            using var stitched = await manual.Completion.WaitAsync(TimeSpan.FromSeconds(3));
            using var expected = PixelChecks.Pattern(310, 332);
            check(stitched is not null && stitched.GetPixelSpan().SequenceEqual(expected.GetPixelSpan()),
                "a new frame can be registered automatically after undoing a manual seam");
        }
        finally { if (!manual.Completion.IsCompleted) manual.Stop(false); }
    }
}
