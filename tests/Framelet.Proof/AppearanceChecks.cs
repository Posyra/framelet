using System.Diagnostics;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media;
using Everywhere.Modding.Testing;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;

namespace Posyra.Framelet.Proof;

internal static class AppearanceChecks
{
    public static async Task UntilAsync(IModTestContext host, Func<bool> ready, int timeoutMs = 3000)
    {
        var clock = Stopwatch.StartNew();
        while (!ready() && clock.Elapsed < TimeSpan.FromMilliseconds(timeoutMs))
        {
            await host.DrainUIAsync();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            await Task.Delay(12);
        }
        if (!ready()) throw new TimeoutException("Presentation did not settle.");
    }

    public static async Task RunAsync(IModTestContext host, Action<bool, string> check)
    {
        foreach (var dark in new[] { true, false })
        foreach (var scheme in Enum.GetValues<PaletteChoice>())
        {
            var palette = new Kit(dark, scheme, MotionChoice.Off);
            var contrast = new[] { Ratio(palette.Accent, palette.Tint), Ratio(palette.Ink, palette.Paper),
                Ratio(palette.Muted, palette.Ground), Ratio(palette.OnSolid, palette.Solid), Ratio(palette.OnSolid, palette.Main.Active) }.Min();
            check(contrast >= 4.5, $"{scheme} {(dark ? "night" : "day")} primary and secondary text contrast ≥ 4.5 ({contrast:0.00})");
        }
        var detached = new Border { IsVisible = false };
        var motion = new Ui.Motion(MotionChoice.Full);
        var flashed = false;
        detached.PropertyChanged += (_, e) =>
        {
            if (e.Property == Visual.IsVisibleProperty && detached.IsVisible && detached.Opacity == 1) flashed = true;
        };
        motion.Present(detached, true, y: 5, scale: .975);
        check(!flashed && detached.Opacity is > 0 and < 1 && detached.RenderTransform?.Value.IsIdentity == false,
            "a detached panel has its entry transform and opacity before the visibility notification");
        var row = new StackPanel { Children = { detached } };
        var window = new Window { Width = 320, Height = 224, Content = row };
        window.Show();
        try
        {
            foreach (var mode in new[] { MotionChoice.Full, MotionChoice.Reduced, MotionChoice.Off })
            {
                var kit = new Kit(false, PaletteChoice.Mint, mode);
                var button = kit.Button(null, "Use", "Use", () => { });
                var surface = kit.Card(button);
                row.Children.Add(surface);
                kit.Motion.Enter(surface, y: 8, scale: .97);
                bool Moves(Control c) => c.Transitions?.OfType<TransformOperationsTransition>().Any() == true;
                check(Moves(button) == (mode == MotionChoice.Full) && Moves(surface) == (mode == MotionChoice.Full) &&
                    (mode == MotionChoice.Off ? surface.Opacity == 1 && button.Transitions is null : surface.Opacity is > 0 and < 1),
                    $"{mode} motion respects reduced movement and immediate visibility");
            }
            // CI can schedule the Loaded callback and the first compositor tick after the
            // nominal duration. Exercise the actual render clock, not a wall-clock delay.
            var elapsed = Stopwatch.StartNew();
            bool Ready() => row.Children.All(child => Math.Abs(child.Opacity - 1) < .00001 && (child.RenderTransform?.Value.IsIdentity ?? true));
            while (!Ready() && elapsed.Elapsed < TimeSpan.FromSeconds(3))
            {
                await host.DrainUIAsync();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                await Task.Delay(16);
            }
            check(Ready(), $"entry transitions settle without leftover opacity, scale or displacement ({elapsed.ElapsedMilliseconds} ms)");
            var card = row.Children[0];
            var full = new Ui.Motion(MotionChoice.Full);
            full.Enter(card);
            full.Present(card, false);
            check(!card.IsHitTestVisible && !full.Showing(card), "a retiring card immediately releases its hit area");
            full.Present(card, true);
            await UntilAsync(host, Ready);
            await Task.Delay(180);
            check(card.IsVisible && card.IsHitTestVisible && Ready(), "re-enter before Loaded cancels a stale exit and its queued entry");
            foreach (var choice in Enum.GetValues<MotionChoice>())
            {
                var move = new Ui.Motion(choice);
                var bounds = new WindowMotion(window, move);
                var end = new PixelPoint(225, 180);
                bounds.To(415, 282, end);
                check(bounds.Moving == (move.Mode == MotionChoice.Full), $"{choice} only full motion interpolates native window bounds");
                bounds.Complete();
                check(window.Width == 415 && window.Height == 282 && window.Position == end && !bounds.Moving,
                    $"{choice} can synchronize every pending bound in one pass before a native drag");
                bounds.To(320, 224, default, 0);
            }
            if (!Ready()) foreach (var surface in row.Children) Console.WriteLine($"opacity {surface.Opacity}, transform {surface.RenderTransform?.Value}");
        }
        finally { window.Close(); }
    }

    private static double Ratio(IBrush a, IBrush b)
    {
        static double Linear(double value) => value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
        static double Light(Color color) => .2126 * Linear(color.R / 255d) + .7152 * Linear(color.G / 255d) + .0722 * Linear(color.B / 255d) + .05;
        var ratio = Light(((ISolidColorBrush)a).Color) / Light(((ISolidColorBrush)b).Color);
        return Math.Max(ratio, 1 / ratio);
    }
}
