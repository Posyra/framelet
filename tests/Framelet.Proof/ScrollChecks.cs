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
        using var cancel = new CancellationTokenSource();
        var second = new ScrollWindow(PixelChecks.Pattern(310, 250), region, settings, host.Services.GetRequiredService<IWindowHelper>(),
            _ => throw new InvalidOperationException("Canceled capture must not request another frame."), 1, cancel.Token);
        second.Show();
        cancel.Cancel();
        check(await second.Completion.WaitAsync(TimeSpan.FromSeconds(3)) is null && !second.IsVisible, "cancellation releases a scroll session without exporting pixels");
    }
}
