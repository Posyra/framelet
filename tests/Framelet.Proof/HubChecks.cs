using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Everywhere.I18N;
using Everywhere.Interop;
using Everywhere.Modding.Testing;
using Everywhere.ProcessIsolation.Automation;
using Everywhere.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Views;
using SkiaSharp;
using static Posyra.Framelet.Proof.PickerChecks;
using static Posyra.Framelet.Core.Tr;

namespace Posyra.Framelet.Proof;

internal sealed class FixturePicker : IScreenSelectionService
{
    public ScreenSelectionMode? Last { get; private set; }

    public Task<Bitmap?> TakeScreenshotAsync(IHostedVisualContext context, ScreenSelectionMode? initialMode, CancellationToken token)
    {
        Last = initialMode;
        using var bitmap = PixelChecks.Pattern(620, 360);
        return Task.FromResult<Bitmap?>(Pixels.ToAvalonia(bitmap));
    }

    public Task<RemoteVisualAnchor?> PickApplicationWindowAsync(IHostedVisualContext context, CancellationToken token) => throw new InvalidOperationException();
    public Task<RemoteVisualAnchor?> PickVisualElementAsync(IHostedVisualContext context, ScreenSelectionMode? initialMode, CancellationToken token) => throw new InvalidOperationException();
}

internal static class HubChecks
{
    public static async Task RunAsync(IModTestContext host, string output, Action<bool, string> check)
    {
        var previous = LocaleManager.CurrentLocale;
        var fixture = await File.ReadAllBytesAsync("tests/fixtures/coast.png");
        try
        {
            foreach (var chinese in new[] { false, true })
            {
                LocaleManager.CurrentLocale = chinese ? LocaleName.ZhHans : LocaleName.En;
                var settings = new FrameletSettings { Theme = chinese ? ThemeChoice.Light : ThemeChoice.Dark, HasNotifications = false };
                var log = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Framelet.Hub.Proof");
                await using var session = new FrameletSession(host.Services, settings, host.DataDirectory, default, log);
                session.Start();
                using var page = new Hub(HostChecks.Id, session, () => { });
                var shots = session.Recent.History;
                var moment = DateTimeOffset.Now;
                using var coast = Pixels.Decode(fixture);
                using var source = SKImage.FromBitmap(coast);
                using var tram = Renderer.Flatten(source, new(new Box(180, 192, 670, 490), []));
                using var panorama = Renderer.Flatten(source, new(new Box(690, 95, 960, 640), []));
                using var card = Clip.Plain("#096D65").Open(25);
                var trip = Clip.Plain(Of("海岸电车 · 拍摄清单\n\n01   保留左侧的车头\n02   标出远处的帆船\n03   确认海报裁切比例", "Coast tram · Photo brief\n\n01   Keep the front of the tram\n02   Mark the distant sailboat\n03   Check the poster crop"));
                using var note = trip.Open(21);
                var ink = new Ink(new SKColor(249, 81, 49), 7, 41, 17);
                using var detail = Renderer.Flatten(source, new(new Box(64, 81, 1036, 720),
                    [new(Tool.Rectangle, new(255,271), new(818,632), ink), new(Tool.Step,new(260,271),default, ink,"1"), new(Tool.Arrow,new(960,209),new(806,327), ink)]));
                var items = new[] { detail, panorama, note, card, tram, coast };
                for (var i = items.Length - 1; i >= 0; i--) shots.Remember(Clip.Picture(items[i], moment.AddMinutes(-12 * i)));
                session.Clipboard.History.Remember(trip);
                session.Clipboard.History.Remember(Clip.Plain("#096D65"));
                session.Clipboard.History.Remember(shots.Items[0]);
                await session.Board.AddAsync(shots.Items[0], default);
                await session.Board.AddAsync(trip, default);
                var window = new Window { Content = page, Width = 1000, Height = 862, WindowDecorations = WindowDecorations.None, RequestedThemeVariant = KitTheme(settings) };
                window.Show();
                try
                {
                    await SettleAsync(host, window);
                    var suffix = chinese ? ".zh-Hans" : "";
                    Renders.Save(page, output, "home" + suffix);
                    check(Find<Button>(page, "Launch.Capture").Bounds.Width > 265 && Find<Button>(page, "Choose.5").IsEffectivelyVisible,
                        "launch page presents real capture actions and six thumbnails");
                    Click(window, Find<Button>(page, "Choose.0"));
                    await SettleAsync(host, window);
                    Click(window, Find<Button>(page, "Choose.1"));
                    await SettleAsync(host, window);
                    check(page.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == Of("已选 2 张", "2 selected")), "manual join bar reflects selection order");
                    Renders.Save(page, output, "join" + suffix);
                    foreach (var tab in new[] { "Pins", "Clipboard", "Keys", "Recent" })
                    {
                        Click(window, Find<Button>(page, "Page." + tab));
                        await SettleAsync(host, window);
                        Renders.Save(page, output, "hub-" + tab.ToLowerInvariant() + suffix);
                    }
                    window.Width = 472;
                    await SettleAsync(host, window);
                    Renders.Save(page, output, "home-narrow" + suffix);
                    var first = Find<Button>(page, "Launch.Capture");
                    var next = Find<Button>(page, "Launch.Ask");
                    check(first.TranslatePoint(default, page)?.Y < next.TranslatePoint(default, page)?.Y && first.Bounds.Width >= 400,
                        "narrow host stacks launch controls without horizontal scrolling");
                }
                finally { window.Close(); }
            }
        }
        finally { LocaleManager.CurrentLocale = previous; }
    }

    private static Avalonia.Styling.ThemeVariant KitTheme(FrameletSettings settings) => settings.Theme == ThemeChoice.Light ?
        Avalonia.Styling.ThemeVariant.Light : Avalonia.Styling.ThemeVariant.Dark;

    internal sealed class WindowCounter
    {
        public int Active { get; private set; }
        public void Add(Window window)
        {
            Active++;
            window.Closed += (_, _) => Active--;
        }
    }

    public static async Task<WindowCounter> ExercisePackageAsync(IModTestContext host, Action<bool, string> check)
    {
        var main = host.Services.GetRequiredService<MainViewModel>();
        var route = main.Items.Single(i => i.Tag as string == HostChecks.Id).Route;
        var page = (Control)route!;
        var window = new Window { Width = 1050, Height = 765, Content = page };
        var opened = new List<Window>();
        var counter = new WindowCounter();
        using var hook = Window.WindowOpenedEvent.AddClassHandler<Window>((win, _) =>
        {
            if (win.GetType().Assembly.GetName().Name == "Framelet" && !opened.Contains(win)) opened.Add(win);
        }, RoutingStrategies.Direct, true);
        window.Show();
        try
        {
            await SettleAsync(host, window);
            check(page.Name == "FrameletHub" && Find<Button>(page, "Launch.Ask").IsEffectivelyVisible, "the release-loaded sidebar hosts the actual capture controls");
            Click(window, Find<Button>(page, "Quick.Region"));
            await WaitAsync(() => opened.Any(w => w.GetType().Name == "EditorWindow" && w.IsVisible));
            var editor = opened.Last(w => w.GetType().Name == "EditorWindow");
            await SettleAsync(host, editor);
            var picker = (FixturePicker)host.Services.GetRequiredService<IScreenSelectionService>();
            check(picker.Last == ScreenSelectionMode.Free && window.IsVisible, "the full command invokes the host picker and restores the main window");
            KeyPress(editor, Key.R);
            CanvasChecks.Drag(editor, new(320, 233), new(540, 382));
            Click(editor, Find<Button>(editor, "Pin"));
            await WaitAsync(() => opened.Any(w => w.GetType().Name == "PinWindow"));
            var pin = opened.Last(w => w.GetType().Name == "PinWindow");
            await SettleAsync(host, window);
            check(!editor.IsVisible && pin.IsVisible && Find<Button>(page, "Choose.0").IsVisible,
                "a real selection result becomes a pin and one recent image in the packaged mod");
            KeyPress(pin, Key.C);
            await Task.Delay(170);
            Click(window, Find<Button>(page, "Page.Clipboard"));
            await SettleAsync(host, window);
            Click(window, Find<Button>(page, "OpenPinHistory"));
            await WaitAsync(() => opened.Any(w => w.GetType().Name == "ClipboardPicker"));
            var history = opened.Last(w => w.GetType().Name == "ClipboardPicker");
            await SettleAsync(host, history);
            KeyPress(history, Key.Enter);
            await WaitAsync(() => opened.Count(w => w.GetType().Name == "PinWindow") == 2);
            check(!history.IsVisible && opened.Count(w => w.GetType().Name == "PinWindow" && w.IsVisible) == 2,
                "the real history picker pins the selected clipboard image");
            Click(window, Find<Button>(page, "Quick.Region"));
            await WaitAsync(() => opened.Any(w => w.GetType().Name == "EditorWindow" && w.IsVisible));
            await SettleAsync(host, window);
            Click(window, Find<Button>(page, "OpenPinHistory"));
            await WaitAsync(() => opened.Any(w => w.GetType().Name == "ClipboardPicker" && w.IsVisible));
            var looking = opened.Last(w => w.GetType().Name == "ClipboardPicker");
            await SettleAsync(host, looking);
            KeyPress(looking, Key.F4);
            foreach (var item in opened.Where(w => w.IsVisible && w.GetType().Name is "EditorWindow" or "ClipboardPicker" or "PinWindow"))
                counter.Add(item);
            check(counter.Active == 4 && Find<Border>(looking, "HistoryPreview").IsVisible,
                $"two pins, one editor and a live history preview are open before hot unload ({counter.Active} active windows)");
            return counter;
        }
        finally
        {
            window.Content = null;
            window.Close();
            opened.Clear();
            await host.DrainUIAsync();
        }

        async Task WaitAsync(Func<bool> ready)
        {
            for (var i = 0; i < 90 && !ready(); i++) { await host.DrainUIAsync(); await Task.Delay(35); }
            if (!ready()) throw new InvalidOperationException("No expected mod window. Opened " + string.Join(", ", opened.Select(w => w.GetType().Name)));
        }
    }
}
