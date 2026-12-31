using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Everywhere.Common;
using Everywhere.Configuration;
using Everywhere.Interop;
using Everywhere.Modding.Testing;
using Everywhere.Views;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using ShadUI;
using ShadUI.Themes;

namespace Posyra.Framelet.Proof;

internal static class ThemeChecks
{
    public static async Task RunAsync(IModTestContext host, Action<bool, string> check)
    {
        await CheckMotionAsync(host, check);
        var app = Application.Current!;
        var requested = app.RequestedThemeVariant;
        var appearance = AppearanceManager.Shared;
        var originalAccent = appearance.EffectiveAccentColor;
        var temporary = new ResourceDictionary();
        var settings = new FrameletSettings { Motion = MotionChoice.Off };
        using var monitor = new ClientTheme();
        var kit = Kit.For(settings);
        var custom = Kit.For(new FrameletSettings { Theme = ThemeChoice.Light, Palette = PaletteChoice.Iris });
        var fixedPaper = custom.Paper.Color;
        var fixedFill = custom.Main.Solid.Color;
        var active = kit.Button(null, "Example", "Example", () => { }, Tone.Solid);
        var gradient = Kit.Wash(kit.Paper, kit.Tint);
        var border = new Border { Background = gradient, Child = active };
        var win = new Window { Content = border, Width = 300, Height = 120, RequestedThemeVariant = kit.Theme };
        var fill = active.Background;
        async Task Settle()
        {
            for (var n = 0; n < 4; n++) { await host.DrainUIAsync(); await Task.Delay(8); }
        }
        using var canvas = new Posyra.Framelet.Views.PixelCanvas(PixelChecks.Pattern(220, 130), settings, true, kit);
        var ink = canvas.Ink.Color;
        var sample = canvas.ColorAt(new SkiaSharp.SKPoint(36, 40));
        try
        {
            win.Show();
            check(active.FocusAdorner?.Build() is Border { CornerRadius.TopLeft: > 0, IsHitTestVisible: false, BorderThickness.Top: > 0 },
                "keyboard focus uses a rounded client-color outline");
            check(settings.Palette == PaletteChoice.Everywhere && settings.Theme == ThemeChoice.System, "client theme and accent are both defaults");
            foreach (var variant in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                app.RequestedThemeVariant = variant;
                await Settle();
                Color Value(string key) => app.TryGetResource(key, variant, out var raw) && raw is Color color ? color : throw new InvalidOperationException(key);
                check(win.ActualThemeVariant == variant && kit.IsDark == (variant == ThemeVariant.Dark) &&
                    kit.Paper.Color == Value("PopupBackgroundColor") && kit.Ink.Color == Value("ForegroundColor") &&
                    kit.Line.Color == Value("BorderColor") && gradient.GradientStops[0].Color == kit.Paper.Color,
                    $"{variant} resolves real client text, border, popups and gradients on the same window ({win.ActualThemeVariant}, {kit.Paper.Color})");
                foreach (var accent in new[] { Color.Parse("#FCF25D"), Color.Parse("#FA58A9"), Color.Parse("#080510"), originalAccent })
                {
                    appearance.UpdateAccentColor(accent);
                    await Settle();
                    check(fill == active.Background && kit.Main.Solid.Color == accent && ((ISolidColorBrush)fill!).Color == accent &&
                        gradient.GradientStops[1].Color == kit.Main.Tint.Color && Ratio(kit.Main.Ink.Color, kit.Main.Tint.Color) >= 4.5 &&
                        Ratio(kit.OnSolid.Color, accent) >= 4.5 && Ratio(kit.OnSolid.Color, kit.Main.Active.Color) >= 4.5,
                        $"{variant} accent {accent} updates existing controls and keeps readable text and pressed state");
                    check(canvas.LiveColors.Accent == new SkiaSharp.SKColor(accent.R, accent.G, accent.B) && canvas.Ink.Color == ink &&
                        canvas.ColorAt(new SkiaSharp.SKPoint(36, 40)) == sample, "selection chrome follows the accent without recoloring annotations or pixels");
                }
            }
            check(custom.Paper.Color == fixedPaper && custom.Main.Solid.Color == fixedFill && !custom.IsDark,
                "explicit light and custom accent choices survive client appearance edits");
            var borderColor = Color.FromRgb(23, 94, 108);
            temporary["BorderColor"] = borderColor;
            app.Resources.MergedDictionaries.Add(temporary);
            await Settle();
            check(kit.Line.Color == borderColor, "a live client resource dictionary edit reaches existing controls");
            app.Resources.MergedDictionaries.Remove(temporary);
            await Settle();
            monitor.Dispose();
            var previous = kit.Main.Solid.Color;
            appearance.UpdateAccentColor(Colors.Orange);
            await Settle();
            check(kit.Main.Solid.Color == previous, "disposal stops theme updates without rewriting any client setting");
        }
        finally
        {
            win.Close();
            app.Resources.MergedDictionaries.Remove(temporary);
            appearance.UpdateAccentColor(originalAccent);
            app.RequestedThemeVariant = requested;
            await Settle();
        }
    }

    private static async Task CheckMotionAsync(IModTestContext host, Action<bool, string> check)
    {
        var original = MotionAssist.IsReducedMotion;
        var preferences = new Settings(host.Services);
        using var system = new SystemMotion();
        using var coordinator = new ReducedMotionCoordinator(preferences, system);
        var follow = new Ui.Motion(MotionChoice.System);
        var full = new Ui.Motion(MotionChoice.Full);
        var button = new Button();
        var row = new Grid { Children = { button } };
        var window = new Window { Content = row, Width = 320, Height = 250 };
        var bounds = new WindowMotion(window, follow);
        using var canvas = new Posyra.Framelet.Views.PixelCanvas(PixelChecks.Pattern(300, 210), new FrameletSettings(), false);
        static bool Moves(Control c) => c.Transitions?.OfType<TransformOperationsTransition>().Any() == true;
        try
        {
            await coordinator.InitializeAsync(default);
            follow.Interactive(button);
            row.Children.Add(canvas);
            window.Show();
            await host.DrainUIAsync();
            check(follow.Mode == MotionChoice.Full && Moves(button) && follow.CanMove(canvas),
                "the default motion choice follows Everywhere's live system preference");
            var target = new PixelPoint(105, 115);
            bounds.To(395, 295, target, duration: 60000);
            check(bounds.Moving, "full movement starts a retargetable window transition");
            system.Change(true);
            await AppearanceChecks.UntilAsync(host, () => !bounds.Moving);
            check(follow.Mode == MotionChoice.Reduced && !follow.CanMove(canvas) && window.Width == 395 &&
                window.Height == 295 && window.Position == target, "system reduction settles a moving window at its exact target");
            canvas.Zoom(1.36);
            check(!canvas.IsZooming && full.CanMove(canvas), "reduced zoom is immediate while an explicit Framelet Full choice wins");
            preferences.Display.ReduceMotion = ReduceMotionMode.Off;
            await host.DrainUIAsync();
            canvas.Zoom(1.2);
            check(follow.CanMove(canvas) && canvas.IsZooming && !new Ui.Motion(MotionChoice.Reduced).CanMove(canvas) &&
                !new Ui.Motion(MotionChoice.Off).CanMove(canvas), "client Off overrides the OS while Framelet Fades only and Off remain explicit");
            var surface = new Border();
            follow.Enter(surface, y: 6);
            MotionAssist.SetIsReducedMotion(row, true);
            row.Children.Add(surface);
            await AppearanceChecks.UntilAsync(host, () => !canvas.IsZooming && !Moves(surface));
            check(!follow.CanMove(canvas) && full.CanMove(button) && !Moves(button) && surface.RenderTransform?.Value.IsIdentity != false,
                "inherited reductions reach existing controls and panels prepared before insertion");
            row.ClearValue(MotionAssist.IsReducedMotionProperty);
            check(follow.CanMove(canvas) && Moves(button), "clearing a local reduction restores movement without rebuilding the panel");
            system.Change(false);
            preferences.Display.ReduceMotion = ReduceMotionMode.On;
            await host.DrainUIAsync();
            check(follow.Mode == MotionChoice.Reduced && !follow.CanMove(canvas) && full.CanMove(button),
                "client On overrides a system that allows animation");
        }
        finally
        {
            window.Close();
            coordinator.Dispose();
            MotionAssist.IsReducedMotion = original;
            await host.DrainUIAsync();
        }
    }

    private sealed class SystemMotion : ISystemMotionSettings
    {
        public bool IsReducedMotionPreferred { get; private set; }
        public event EventHandler<bool>? ReducedMotionPreferredChanged;
        public void Change(bool value) => ReducedMotionPreferredChanged?.Invoke(this, IsReducedMotionPreferred = value);
        public void Dispose() => ReducedMotionPreferredChanged = null;
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }

    private static double Ratio(Color a, Color b)
    {
        static double Linear(double v) => v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        static double L(Color c) => .2126 * Linear(c.R / 255d) + .7152 * Linear(c.G / 255d) + .0722 * Linear(c.B / 255d);
        var l = L(a);
        var r = L(b);
        return (Math.Max(l, r) + .05) / (Math.Min(l, r) + .05);
    }
}
