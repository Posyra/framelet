using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Input;
using Avalonia.VisualTree;
using Everywhere.I18N;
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
    public static async Task RunAsync(IModTestContext host, string output, Action<bool, string> check)
    {
        var desktop = new PixelRect(-1920, -130, 1920, 1080);
        var image = new Box(0, 0, 3840, 2160);
        var screen = new PixelRect(-1831, 96, 307, 520);
        var area = Region.ToSource(desktop, image, screen);
        check(area == new Box(178, 452, 614, 1040) && new Region(desktop, image, area).ScreenSelection == screen,
            "negative display origins and Retina backing pixels round-trip");
        var clipped = Region.ToSource(desktop, image, new PixelRect(-10, -140, 100, 70));
        check(clipped == new Box(3820, 0, 20, 120), "window hints are clipped to the active display");
        var tracking = new ScrollCadence(360, true);
        var fixedRate = new ScrollCadence(360, false);
        var pace = tracking.Initial;
        var slow = tracking.Advance(JoinState.Added, 32, 900, 0);
        var fast = tracking.Advance(JoinState.Added, 560, 900, 0);
        var quiet = Enumerable.Range(0, 8).Select(_ => tracking.Advance(JoinState.Unchanged, 0, 900, 0)).ToArray();
        check(pace < 160 && slow < 160 && fast < slow && quiet[^1] == 360 && fixedRate.Initial == 360 &&
            fixedRate.Advance(JoinState.Added, 560, 900, 0) == 360 && new ScrollCadence(2500, true).Initial == 2500,
            $"adaptive capture primes the first flick, follows momentum and returns to idle ({pace}/{slow}/{fast}/{quiet[^1]} ms)");
        var settings = new FrameletSettings { ScrollInterval = 300 };
        var work = new PixelRect(-2560, -512, 2560, 1440);
        var safe = ScrollDock.Choose(work, new(-2290, -405, 1730, 1025), 1.5, true);
        var compact = ScrollDock.Choose(work, work, 1.5, true);
        check(safe.Expanded && !safe.Overlaps && safe.Position.X > -560 && safe.Width <= 250,
            "the preview fits beside a middle viewport on a negative-origin 150% display");
        check(!compact.Expanded && compact.Overlaps && compact.Height == 56 && compact.Width < 420,
            "a full-display selection uses the compact toolbar and flags it for exclusion");
        var moved = compact.At(new(780, 2000), work, work, 1.5);
        var open = ScrollDock.Choose(work, work, 1.5, true, forced: true).Beside(moved, work, work, 1.5);
        check(moved.Position.X + 597 == work.Right - 18 && moved.Position.Y + 84 == work.Bottom - 18 &&
            open.Position.X + 372 == work.Right - 18 && open.Position.Y + 372 == work.Bottom - 18 &&
            compact.Beside(open, work, work, 1.5) == moved,
            "a dragged toolbar stays on the same monitor and opens inward from its nearest corner at 150%");
        var narrow = ScrollDock.Choose(new(0, 0, 640, 960), new(0, 0, 640, 960), 2, true);
        check(narrow.Stacked && narrow.Width == 312 && narrow.Height == 94, "a narrow 2x display reserves two rows for the preview and actions");
        await SteadyPreviewAsync(host, check);
        await IntermittentAsync(host, check);
        var canceled = false;
        var countdown = new Feedback(settings, host.Services.GetRequiredService<IWindowHelper>(), "3", false, () => canceled = true);
        check(countdown.Position != default, "feedback has a screen position before its first native paint");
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
        int events = 0, movements = 0;
        var scrolling = false;
        var controls = new ScrollWindow(first, region, settings, host.Services.GetRequiredService<IWindowHelper>(), _ =>
        {
            events++;
            return Task.FromResult(PixelChecks.Pattern(310, 250, !scrolling ? 0 : ++movements == 1 ? 60 : 135));
        }, 1, default);
        controls.Show();
        try
        {
            await SettleAsync(host, controls);
            Click(controls, Find<Button>(controls, "PauseScroll"));
            // The initial burst may already have sampled the stationary desktop
            // while native layout settled. Count only reads after the pause click.
            var atPause = events;
            await Task.Delay(370);
            check(events == atPause, "paused scroll control never requests a frame");
            scrolling = true;
            Click(controls, Find<Button>(controls, "PauseScroll"));
            for (var n = 0; n < 40 && movements < 2; n++) await Task.Delay(65);
            check(movements >= 2, "adaptive sampling resumes after the pause");
            await Task.Delay(100);
            Click(controls, Find<Button>(controls, "FinishScroll"));
            using var assembled = await controls.Completion.WaitAsync(TimeSpan.FromSeconds(3));
            using var reference = PixelChecks.Pattern(310, 385);
            check(assembled is { Height: 385 } && assembled.GetPixelSpan().SequenceEqual(reference.GetPixelSpan()),
                "the scrolling window samples, aligns, stops and returns a complete image for editing");
        }
        finally { if (controls.IsVisible) controls.Close(); }
        var full = new Region(new(0, 0, 8192, 8192), new(0, 0, 320, 235), new(0, 0, 320, 235));
        var stable = true;
        var reads = 0;
        var changes = 0;
        var instructions = 0;
        var disabled = 0;
        var positions = new HashSet<PixelPoint>();
        ScrollWindow? overlay = null;
        overlay = new ScrollWindow(PixelChecks.Pattern(320, 235), full, new FrameletSettings { ScrollInterval = 160, Motion = MotionChoice.Full },
            host.Services.GetRequiredService<IWindowHelper>(), _ =>
            {
                stable &= overlay is { Opacity: 1, IsVisible: true };
                positions.Add(overlay!.Position);
                reads++;
                var at = reads switch { 1 or 3 => 700, 2 or 4 => 0, _ => Math.Min((reads - 3) / 2, 4) * 25 };
                return Task.FromResult(PixelChecks.Pattern(320, 235, at));
            }, 1, default);
        check(overlay.Content is Control { Opacity: > 0 and < 1, RenderTransform.Value.IsIdentity: false },
            "the scroll dock has its entrance state before Show");
        overlay.Show();
        var summary = Find<TextBlock>(overlay, "ScrollSummary");
        var guide = Find<TextBlock>(overlay, "ScrollGuide");
        var buttons = new[] { "PauseScroll", "FinishScroll", "CancelScroll", "UndoScroll", "ReviewScroll" }
            .Select(id => Find<Button>(overlay, id)).ToArray();
        void OnVisibility(object? sender, AvaloniaPropertyChangedEventArgs args)
        {
            if (args.Property == Visual.IsVisibleProperty || args.Property == Visual.OpacityProperty && sender is not Button) changes++;
            if (sender == guide && args.Property == TextBlock.TextProperty) instructions++;
            if (args.Property == InputElement.IsEnabledProperty && sender is Button { IsEnabled: false }) disabled++;
        }
        foreach (var button in buttons) button.PropertyChanged += OnVisibility;
        overlay.PropertyChanged += OnVisibility;
        summary.PropertyChanged += OnVisibility;
        guide.PropertyChanged += OnVisibility;
        try
        {
            var preview = Find<ScrollPreview>(overlay, "ScrollPreview");
            await AppearanceChecks.UntilAsync(host, () => reads >= 14 && preview.Pages == 5, 8000);
            check(stable && changes == 0 && instructions <= 1 && summary.Text == "320 × 335",
                $"the full-screen panel and its labels stay visible across alternating movement and idle frames ({reads} reads, {changes} fades, {instructions} instruction changes)");
            check(disabled == 0 && positions.Count == 1 && buttons.All(button => button.IsEnabled && button.IsEffectivelyVisible),
                $"no button blinks off or moves after alternating unmatchable frames, idle samples and accepted joins ({disabled} disables, {positions.Count} dock positions)");
            var originalGuide = guide.Text;
            var finish = Find<Button>(overlay, "FinishScroll");
            var finishPoint = finish.TranslatePoint(new Point(finish.Bounds.Width / 2, 12), overlay)!.Value;
            overlay.MouseMove(finishPoint);
            await AppearanceChecks.UntilAsync(host, () => guide.Text?.Contains("F1") == true, 2200);
            check(ToolTip.GetTip(finish) is null && !ToolTip.GetIsOpen(finish) && guide.Text != originalGuide,
                "a hover hint uses the existing label without opening a separate window over captured pixels");
            var grip = Find<StackPanel>(overlay, "ScrollGrip");
            var press = grip.TranslatePoint(new Point(grip.Bounds.Width / 2, 12), overlay)!.Value;
            overlay.MouseMove(press);
            var before = overlay.Position;
            overlay.MouseDown(press, MouseButton.Left);
            await Task.Delay(220);
            var frozen = reads;
            overlay.MouseMove(press + new Point(-80, 60), RawInputModifiers.LeftMouseButton);
            await Task.Delay(230);
            check(guide.Text == originalGuide && overlay.Position == new PixelPoint(before.X - 80, before.Y + 60) &&
                reads == frozen && overlay is { IsVisible: true, Opacity: 1 },
                "dragging the status grip suspends capture, moves the live dock and restores its ordinary status");
            overlay.MouseUp(press, MouseButton.Left);
            await AppearanceChecks.UntilAsync(host, () => reads > frozen, 2000);
            check(preview.Pages == 5 && changes == 0, "sampling resumes at the new position without a flash or spurious seam");
            for (var i = 0; i < 2; i++)
            {
                overlay.MouseDown(press, MouseButton.Left);
                overlay.MouseUp(press, MouseButton.Left);
            }
            await SettleAsync(host, overlay);
            await Task.Delay(250);
            check(overlay.Position == before, "double-clicking the status grip returns the dock to its original automatic position");
        }
        finally
        {
            foreach (var button in buttons) button.PropertyChanged -= OnVisibility;
            overlay.PropertyChanged -= OnVisibility;
            summary.PropertyChanged -= OnVisibility;
            guide.PropertyChanged -= OnVisibility;
            overlay.Stop(false);
            await overlay.Completion.WaitAsync(TimeSpan.FromSeconds(3));
        }
        ObstructionChecks(check);
        await FinalSampleAsync(host, region, check);
        await AnimatedAsync(host, output, check);
        await ManualAsync(host, settings, check);
        await RecoverAsync(host, output, check);
        using var cancel = new CancellationTokenSource();
        var second = new ScrollWindow(PixelChecks.Pattern(310, 250), region, settings, host.Services.GetRequiredService<IWindowHelper>(),
            _ => throw new InvalidOperationException("Canceled capture must not request another frame."), 1, cancel.Token);
        second.Show();
        cancel.Cancel();
        check(await second.Completion.WaitAsync(TimeSpan.FromSeconds(3)) is null && !second.IsVisible, "cancellation releases a scroll session without exporting pixels");
    }

    private static async Task IntermittentAsync(IModTestContext host, Action<bool, string> check)
    {
        var frame = 0;
        int[] offsets = [740, 740, 740, 0, 740, 740, 740, 0, 0, 65, 20, 65, 33, 65, 41, 65, 131];
        var area = new Region(new(0, 0, 1280, 720), new(0, 0, 1280, 720), new(10, 72, 320, 235));
        var window = new ScrollWindow(PixelChecks.Pattern(320, 235), area,
            new FrameletSettings { ScrollInterval = 160, Motion = MotionChoice.Full }, host.Services.GetRequiredService<IWindowHelper>(), _ =>
            Task.FromResult(PixelChecks.Pattern(320, 235, offsets[Math.Min(frame++, offsets.Length - 1)])), 1, default);
        window.Show();
        try
        {
            var guide = Find<TextBlock>(window, "ScrollGuide");
            var review = Find<Button>(window, "ReviewScroll");
            var preview = Find<ScrollPreview>(window, "ScrollPreview");
            var instructions = new List<string>();
            var enabled = new List<bool>();
            guide.PropertyChanged += (_, change) => { if (change.Property == TextBlock.TextProperty) instructions.Add(guide.Text ?? ""); };
            review.PropertyChanged += (_, change) => { if (change.Property == InputElement.IsEnabledProperty) enabled.Add(review.IsEnabled); };
            await AppearanceChecks.UntilAsync(host, () => preview.Pages == 3, 9000);
            check(instructions.Count is >= 2 and <= 3 && enabled is [true, false, true],
                $"a single quiet frame between lost overlaps and three momentary reversals do not blink the guide or review button ({instructions.Count} labels, {enabled.Count} availability changes)");
            window.Stop(true);
            using var joined = await window.Completion.WaitAsync(TimeSpan.FromSeconds(4));
            using var reference = PixelChecks.Pattern(320, 366);
            check(joined is not null && joined.GetPixelSpan().SequenceEqual(reference.GetPixelSpan()),
                "stabilizing progress messages never delays a trusted append or admits an extra row");
        }
        finally { if (!window.Completion.IsCompleted) window.Stop(false); }
    }

    private static async Task SteadyPreviewAsync(IModTestContext host, Action<bool, string> check)
    {
        using var preview = new ScrollPreview(Ui.Kit.For(new FrameletSettings { Motion = MotionChoice.Full }));
        var window = new Window { Width = 220, Height = 140, Content = preview, WindowDecorations = WindowDecorations.None };
        window.Show();
        try
        {
            await SettleAsync(host, window);
            var opaque = true;
            for (var n = 0; n < 6; n++)
            {
                using var thumb = new ScrollSnapshot(Pixels.New(98 - n * 5, 512), Pixels.New(300, 480));
                thumb.Detail!.Erase(SKColors.SkyBlue);
                thumb.Overview.Erase(SKColors.SkyBlue);
                preview.Update(thumb, n + 1, 91, 1900 + n * 91);
                for (var phase = 0; phase < 3; phase++)
                {
                    await Task.Delay(19);
                    using var frame = new RenderTargetBitmap(new(220, 140), new(96, 96));
                    frame.Render(preview);
                    using var rendered = Pixels.FromAvalonia(frame);
                    opaque &= rendered.GetPixel(155, 70) == SKColors.SkyBlue;
                }
            }
            check(opaque, "18 frames during interrupted preview updates retain exact color and opacity");
        }
        finally { window.Close(); }
    }

    private static void ObstructionChecks(Action<bool, string> check)
    {
        const int width = 780, height = 510;
        var top = new Box(width - 420, 8, 408, 75);
        foreach (var direction in new[] { 1, -1 })
        {
            var offsets = new[] { 0, 1, 76, 455, 553, 654 };
            var y = direction > 0 ? 0 : offsets[^1];
            using var join = new ScrollJoiner(PixelChecks.Pattern(width, height, y));
            var panel = direction > 0 ? top : top with { Y = height - top.Bottom };
            var ok = true;
            foreach (var delta in offsets)
            {
                using var frame = PixelChecks.Pattern(width, height, y + delta * direction);
                using var noisy = frame.Copy();
                noisy.Erase(new SKColor(255, (byte)delta, 20), panel.Pixels);
                var status = join.Append(noisy, obstruction: panel);
                ok &= status == (delta == 0 ? JoinState.Unchanged : JoinState.Added);
            }
            check(ok && join.Height == height + offsets[^1], $"ignore a changing control panel through small and large scrolls ({direction})");
            check(join.CorrectLast(direction * (height - 1)) == JoinState.Obstructed &&
                join.CorrectLast(direction * (offsets[^1] - offsets[^2])) == JoinState.Added,
                "manual correction cannot admit any covered rows");
            using var result = join.Finish();
            using var reference = PixelChecks.Pattern(width, height + offsets[^1]);
            check(result.GetPixelSpan().SequenceEqual(reference.GetPixelSpan()), $"no toolbar, duplicate or missing row in the final output ({direction})");
            check(join.Undo() && join.Height == height + offsets[^2], "undo restores the obstruction and last safe seam");
        }
        using var reverse = new ScrollJoiner(PixelChecks.Pattern(width, height, 70));
        using var incoming = PixelChecks.Pattern(width, height);
        check(reverse.Append(incoming, obstruction: top) == JoinState.MovePanel && reverse.Height == height,
            "upward capture parks an overlapping panel at the opposite edge before admitting a new frame");
    }

    private static async Task FinalSampleAsync(IModTestContext host, Region region, Action<bool, string> check)
    {
        var settings = new FrameletSettings { ScrollInterval = 2500, Motion = MotionChoice.Off };
        var helper = host.Services.GetRequiredService<IWindowHelper>();
        foreach (var mode in new[] { "active", "paused", "interrupted", "resized" })
        {
            var calls = 0;
            var dock = new ScrollWindow(PixelChecks.Pattern(310, 250), region, settings, helper, _ =>
            {
                calls++;
                if (mode == "resized") return Task.FromResult(PixelChecks.Pattern(312, 250, 93));
                if (mode == "interrupted") throw new IOException("Synthetic interruption");
                return Task.FromResult(PixelChecks.Pattern(310, 250, 93));
            }, 1, default);
            dock.Show();
            try
            {
                await SettleAsync(host, dock);
                if (mode == "paused") Click(dock, Find<Button>(dock, "PauseScroll"));
                dock.Stop(true);
                dock.Stop(true);
                if (mode is "interrupted" or "resized")
                {
                    var retry = Find<Button>(dock, "ScrollNext");
                    await AppearanceChecks.UntilAsync(host, () => retry.IsVisible && retry.IsEnabled || dock.Completion.IsCompleted);
                    check(!dock.Completion.IsCompleted && retry.IsVisible && retry.IsEnabled, $"failed last read invites a retry ({mode})");
                    dock.Stop(true);
                }
                using var output = await dock.Completion.WaitAsync(TimeSpan.FromSeconds(3));
                using var reference = PixelChecks.Pattern(310, mode == "active" ? 343 : 250);
                check(calls == (mode == "paused" ? 0 : 1) && output is not null && output.GetPixelSpan().SequenceEqual(reference.GetPixelSpan()),
                    $"finishing before the next timer tick keeps all pixels without duplicate samples (reader {mode})");
            }
            finally { if (!dock.Completion.IsCompleted) dock.Stop(false); }
        }
        // Finalization requested while a reader holds the viewport must remain single threaded.
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int active = 0, peak = 0, reads = 0;
        var missing = new ScrollWindow(PixelChecks.Pattern(310, 250), region, settings, helper,
            _ => Task.FromResult(PixelChecks.Pattern(310, 250, 1500)), 1, default);
        missing.Show();
        try
        {
            missing.Stop(true);
            var review = Find<Button>(missing, "ReviewScroll");
            await AppearanceChecks.UntilAsync(host, () => review.IsEnabled || missing.Completion.IsCompleted);
            check(!missing.Completion.IsCompleted && missing.IsVisible && review.IsEnabled,
                "a final unregistered jump pauses with a correctable frame rather than silently dropping the last screen");
            missing.Stop(true);
            using var joined = await missing.Completion.WaitAsync(TimeSpan.FromSeconds(4));
            using var original = PixelChecks.Pattern(310, 250);
            check(joined is not null && original.GetPixelSpan().SequenceEqual(joined.GetPixelSpan()),
                "a second Finish explicitly keeps only the verified page");
        }
        finally { if (!missing.Completion.IsCompleted) missing.Stop(false); }
        var busy = new ScrollWindow(PixelChecks.Pattern(310, 250), region, new FrameletSettings { ScrollInterval = 160 }, helper, async token =>
        {
            var index = ++reads;
            peak = Math.Max(peak, ++active);
            started.TrySetResult();
            try { await release.Task.WaitAsync(token); return PixelChecks.Pattern(310, 250, index * 61); }
            finally { active--; }
        }, 1, default);
        busy.Show();
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
            busy.Stop(true);
            release.SetResult();
            using var assembled = await busy.Completion.WaitAsync(TimeSpan.FromSeconds(3));
            using var expected = PixelChecks.Pattern(310, 372);
            check(peak == 1 && reads == 2 && assembled is not null && assembled.GetPixelSpan().SequenceEqual(expected.GetPixelSpan()),
                "a finish during a pending capture drains it and checks the final position without concurrent screen reads");
        }
        finally { if (!busy.Completion.IsCompleted) busy.Stop(false); }
    }

    private static async Task AnimatedAsync(IModTestContext host, string output, Action<bool, string> check)
    {
        var locale = LocaleManager.CurrentLocale;
        using var coast = Pixels.Decode(await File.ReadAllBytesAsync("tests/fixtures/coast.png"));
        using var image = SKImage.FromBitmap(coast);
        const int width = 456, height = 311;
        var region = new Region(new(0, 0, 1280, 720), new(0, 0, 1280, 720), new(218, 120, width, height));
        SKBitmap Slice(int y) => Renderer.Flatten(image, new(new(498, y, width, height), []));
        try
        {
            foreach (var chinese in new[] { true, false })
            {
                LocaleManager.CurrentLocale = chinese ? LocaleName.ZhHans : LocaleName.En;
                var suffix = chinese ? ".zh-Hans" : "";
                var settings = new FrameletSettings { Theme = chinese ? ThemeChoice.Light : ThemeChoice.Dark, ScrollInterval = 160,
                    Motion = MotionChoice.Full };
                var frames = 0;
                var window = new ScrollWindow(Slice(0), region, settings, host.Services.GetRequiredService<IWindowHelper>(), _ =>
                {
                    frames++;
                    return Task.FromResult(frames <= 4 ? PixelChecks.Pattern(width, height, 910) :
                        Slice(frames switch { 5 => 127, 6 => 267, 7 => 422, 8 => 525, _ => 630 }));
                }, 1, default);
                window.Show();
                try
                {
                    await SettleAsync(host, window);
                    var preview = Find<ScrollPreview>(window, "ScrollPreview");
                    await AppearanceChecks.UntilAsync(host, () => preview.Pages == 6, 6500);
                    await Task.Delay(280);
                    await SettleAsync(host, window);
                    var chrome = Find<Border>(window, "ScrollStatus");
                    check(frames >= 9 && preview.Pages == 6 && preview.PixelSize.Height == 512 && preview.PixelSize.Width < 260 && preview.DetailSize.Width == 432,
                        "four non-overlapping frames recover automatically and five accepted steps update a bounded thumbnail");
                    using (var raster = new RenderTargetBitmap(PixelSize.FromSize(preview.Bounds.Size, 1), new(96, 96)))
                    {
                        raster.Render(preview);
                        using var pixels = Pixels.FromAvalonia(raster);
                        check(Enumerable.Range(0, pixels.Width).Select(x => pixels.GetPixel(x, pixels.Height / 2)).Distinct().Count() > 35,
                            "the live preview actually renders the stitched illustration, not an empty panel");
                    }
                    Renders.Save(chrome, output, "scroll" + suffix, 2);
                    Click(window, Find<Button>(window, "PauseScroll"));
                    await Task.Delay(220);
                    await ResizePreviewAsync(host, window, 56, check);
                    await SettleAsync(host, window);
                    check(preview.IsEffectivelyVisible && preview.Bounds.Width > 31 && preview.Bounds.Height > 24 &&
                        chrome.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).All(b =>
                            b.TranslatePoint(default, chrome) is { } p && p.X >= 0 && p.X + b.Bounds.Width <= chrome.Bounds.Width + 1),
                        "the compact bar keeps every control and a real thumbnail within its edges");
                    Renders.Save(chrome, output, "scroll-small" + suffix, 2);
                    await ResizePreviewAsync(host, window, 248, check);
                    await SettleAsync(host, window);
                    check(preview.Pages == 6 && preview.Bounds.Height > 110 && Find<Button>(window, "ScrollGlyph").IsEffectivelyVisible,
                        "expanding the thumbnail preserves all progress without reading another frame");
                    var toggle = Find<Button>(window, "ToggleScrollPreview");
                    var before = frames;
                    var opacityChanges = 0;
                    toggle.PropertyChanged += (_, e) => { if (e.Property == Visual.OpacityProperty && toggle.Opacity < .70) opacityChanges++; };
                    var point = toggle.TranslatePoint(new Point(toggle.Bounds.Width / 2, toggle.Bounds.Height / 2), window)!.Value;
                    window.MouseMove(point);
                    window.MouseDown(point, MouseButton.Left);
                    await AppearanceChecks.UntilAsync(host, () => window.Height < 210);
                    window.MouseUp(point, MouseButton.Left);
                    // Target the live preview itself. A headless mouse move pumps
                    // the next compositor tick before it dispatches, so a saved
                    // center point from the previous size is no longer reliable.
                    toggle.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    await AppearanceChecks.UntilAsync(host, () => window.Height == 248, 4000);
                    await SettleAsync(host, window);
                    check(preview.Pages == 6 && before == frames && !toggle.IsPressed && toggle.Opacity == 1 && opacityChanges == 0 && preview.Bounds.Height > 110,
                        "a quick change of mind reverses the live resize without fading or replacing the thumbnail");
                    window.Stop(true);
                    using var result = await window.Completion.WaitAsync(TimeSpan.FromSeconds(3));
                    using var expected = Renderer.Flatten(image, new(new(498, 0, width, coast.Height), []));
                    check(result is not null && result.GetPixelSpan().SequenceEqual(expected.GetPixelSpan()) && preview.PixelSize == default && preview.DetailSize == default,
                        "a live preview leaves no overlay pixels in the full result and releases its bitmap after finish");
                    if (result is not null) await LongEditorChecks.ReaderAsync(host, output, result, settings, suffix, check);
                }
                finally { if (!window.Completion.IsCompleted) window.Stop(false); }
            }
        }
        finally { LocaleManager.CurrentLocale = locale; }
    }

    private static async Task ResizePreviewAsync(IModTestContext host, ScrollWindow window, int to, Action<bool, string> check)
    {
        var chrome = Find<Border>(window, "ScrollStatus");
        var controls = new[] { "PauseScroll", "CancelScroll", "FinishScroll" }.Select(id => Find<Button>(window, id)).ToArray();
        var positions = new HashSet<Size>();
        var missing = 0;
        Click(window, Find<Button>(window, "ToggleScrollPreview"));
        var until = Environment.TickCount64 + 3000;
        do
        {
            await Task.Delay(12);
            await host.DrainUIAsync();
            window.UpdateLayout();
            if (!positions.Add(chrome.Bounds.Size)) continue;
            foreach (var button in controls)
            {
                var point = button.TranslatePoint(default, chrome);
                if (button.IsEffectivelyVisible && point is { } p && p.X >= -1 && p.Y >= -1 &&
                    button.Bounds.Width >= 25 && button.Bounds.Height >= 25 && p.X + button.Bounds.Width <= chrome.Bounds.Width + 1 &&
                    p.Y + button.Bounds.Height <= chrome.Bounds.Height + 1) continue;
                missing++;
            }
        } while (window.Height != to && Environment.TickCount64 < until);
        check(window.Height == to && missing == 0,
            $"the primary actions remain inside the panel through {positions.Count} intermediate sizes ending at {to} ({missing} clipped buttons)");
    }

    private static async Task RecoverAsync(IModTestContext host, string output, Action<bool, string> check)
    {
        var locale = LocaleManager.CurrentLocale;
        using var coast = Pixels.Decode(await File.ReadAllBytesAsync("tests/fixtures/coast.png"));
        using var source = SKImage.FromBitmap(coast);
        const int shift = 236;
        var height = source.Height - shift;
        SKBitmap View(int y) => Renderer.Flatten(source, new(new(0, y, source.Width, height), []));
        var area = new Box(0, 0, source.Width, height);
        var region = new Region(new PixelRect(0, 0, source.Width, source.Height), new(0, 0, source.Width, source.Height), area);
        try
        {
            foreach (var chinese in new[] { false, true })
            {
                LocaleManager.CurrentLocale = chinese ? LocaleName.ZhHans : LocaleName.En;
                var suffix = chinese ? ".zh-Hans" : "";
                var settings = new FrameletSettings { Theme = chinese ? ThemeChoice.Dark : ThemeChoice.Light,
                    Motion = MotionChoice.Full, ScrollInterval = 180 };
                int automatic = 0, picked = 0;
                var window = new ScrollWindow(View(0), region, settings, host.Services.GetRequiredService<IWindowHelper>(),
                    _ => { automatic++; throw new InvalidOperationException("Lost desktop anchor"); }, 1, default,
                    _ => { picked++; return Task.FromResult<SKBitmap?>(View(shift)); });
                window.Show();
                try
                {
                    await SettleAsync(host, window);
                    var pick = Find<Button>(window, "PickScroll");
                    var align = Find<Button>(window, "ReviewScroll");
                    var summary = Find<TextBlock>(window, "ScrollSummary");
                    await AppearanceChecks.UntilAsync(host, () => pick.IsEnabled && pick.IsVisible && pick.Bounds.Width > 0);
                    check(automatic == 1 && picked == 0, "after a lost desktop anchor the original frame is retained without invoking a system picker");
                    Click(window, pick);
                    await AppearanceChecks.UntilAsync(host, () => window.IsVisible && align.IsEnabled);
                    check(picked == 1 && summary.Text?.Contains(coast.Height.ToString()) == true,
                        "an explicit manual frame recovers the automatic session and aligns a detailed illustration");
                    await Task.Delay(260);
                    await SettleAsync(host, window);
                    Renders.Save(Find<Border>(window, "ScrollStatus"), output, "live-recovered" + suffix, 2);
                    var rest = window.Position;
                    var size = window.Height;
                    var intermediate = false;
                    void Resized(object? sender, SizeChangedEventArgs args) => intermediate |= args.NewSize.Height > size && args.NewSize.Height < 296;
                    window.SizeChanged += Resized;
                    Click(window, align);
                    await AppearanceChecks.UntilAsync(host, () => window.Height == 296);
                    window.SizeChanged -= Resized;
                    check(intermediate && !Find<Button>(window, "FinishScroll").IsEnabled, "opening a seam review passes through intermediate native heights and protects the unconfirmed seam");
                    await Task.Delay(235);
                    await SettleAsync(host, window);
                    var adjust = Find<Slider>(window, "ScrollDistance");
                    check((int)adjust.Value == shift, "review starts at the measured displacement instead of half a viewport");
                    Renders.Save(Find<Border>(window, "ScrollStatus"), output, "seam" + suffix, 1.75);
                    adjust.Value = shift - 8;
                    Click(window, Find<Button>(window, "AcceptSeam"));
                    await AppearanceChecks.UntilAsync(host, () => window.Height == size && window.Position == rest && align.IsEnabled);
                    check(summary.Text?.Contains((coast.Height - 8).ToString()) == true && picked == 1 && automatic == 1,
                        "correcting a seam returns to the exact parked size without reading another frame");
                    Click(window, align);
                    await AppearanceChecks.UntilAsync(host, () => window.Height == 296);
                    await SettleAsync(host, window);
                    Find<Slider>(window, "ScrollDistance").Value = shift;
                    Click(window, Find<Button>(window, "AcceptSeam"));
                    window.Stop(true);
                    using var result = await window.Completion.WaitAsync(TimeSpan.FromSeconds(4));
                    check(result is not null && result.GetPixelSpan().SequenceEqual(coast.GetPixelSpan()) && !window.IsVisible,
                        "an immediate finish waits for a confirmed seam and returns every original illustration pixel exactly once");
                }
                finally { if (window.IsVisible) window.Close(); }
            }
        }
        finally { LocaleManager.CurrentLocale = locale; }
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
            var rest = manual.ClientSize;
            var live = Find<ScrollPreview>(manual, "ScrollPreview");
            check(live.Pages == 1 && live.Bounds.Width > 180 && live.Bounds.Height > 110 && live.PixelSize.Width == 310,
                $"the first actual thumbnail has a nonempty layout ({live.Bounds.Size})");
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
            await Wait(() => undo.IsEnabled && manual.ClientSize == rest);
            await SettleAsync(host, manual);
            check(live.Pages == 2 && live.PixelSize.Height == 353, "the preview reflects the confirmed manual offset");
            var summary = Find<TextBlock>(manual, "ScrollSummary");
            check(summary.Text?.Contains("353") == true, "manual seam commits exactly the requested number of pixels");
            Click(manual, undo);
            check(summary.Text?.Contains("250") == true && !undo.IsEnabled && Find<ScrollPreview>(manual, "ScrollPreview").Pages == 1,
                "undo restores the preceding complete viewport and immediately refreshes its thumbnail");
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
