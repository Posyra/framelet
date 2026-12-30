using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Everywhere.I18N;
using Everywhere.AI;
using Everywhere.Configuration;
using Everywhere.Chat;
using Everywhere.Harness;
using Everywhere.Interop;
using Everywhere.Modding.Testing;
using Everywhere.ProcessIsolation.Automation;
using Everywhere.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Posyra.Framelet.Core;
using Posyra.Framelet.Platform;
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
                var root = Path.Combine(host.DataDirectory, chinese ? "hub-zh" : "hub-en");
                await using var session = new FrameletSession(host.Services, settings, root, default, log);
                session.Start();
                using var page = new Hub(HostChecks.Id, session, () => { });
                var shots = session.Recent.History;
                var moment = DateTimeOffset.Now;
                using var coast = Pixels.Decode(fixture);
                using var source = SKImage.FromBitmap(coast);
                using var tram = Renderer.Flatten(source, new(new Box(190, 200, 702, 532), []));
                using var panorama = Renderer.Flatten(source, new(new Box(818, 110, 810, 564), []));
                using var card = Clip.Plain("#096D65").Open(25);
                var trip = Clip.Plain(Of("海岸电车 · 拍摄清单\n\n01   保留左侧的车头\n02   标出远处的帆船\n03   确认海报裁切比例", "Coast tram · Photo brief\n\n01   Keep the front of the tram\n02   Mark the distant sailboat\n03   Check the poster crop"));
                using var note = trip.Open(21);
                var ink = new Ink(new SKColor(249, 81, 49), 7, 41, 17);
                using var detail = Renderer.Flatten(source, new(new Box(64, 81, 1036, 720),
                    [new(Tool.Rectangle, new(292,245), new(836,711), ink), new(Tool.Step,new(292,245),default, ink,"1"), new(Tool.Arrow,new(998,209),new(837,355), ink)]));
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
                    await Task.Delay(440);
                    await SettleAsync(host, window);
                    Renders.Save(page, output, "home" + suffix);
                    check(Find<Button>(page, "Launch.Capture").Bounds.Width > 265 && Find<Button>(page, "Choose.5").IsEffectivelyVisible,
                        "launch page presents real capture actions and six thumbnails");
                    var launch = Find<Button>(page, "Launch.Capture");
                    var tiles = Find<Grid>(page, "Tiles");
                    var edge = tiles.Children[2].TranslatePoint(new Point(tiles.Children[2].Bounds.Width, 0), page);
                    var last = Find<Button>(page, "Launch.Pin");
                    check(edge is { } right && Math.Abs(right.X - last.TranslatePoint(new Point(last.Bounds.Width, 0), page)!.Value.X) <= 1 &&
                        Find<Image>(page, "Art.Ask").Bounds.Width > 70, "workspace illustrations render and the gallery aligns with the action grid");
                    var before = Find<Image>(page, "HubPreview").Source;
                    Click(window, Find<Button>(page, "Choose.0"));
                    await SettleAsync(host, window);
                    check(ReferenceEquals(launch, Find<Button>(page, "Launch.Capture")) && ReferenceEquals(before, Find<Image>(page, "HubPreview").Source),
                        "join selection retains launcher controls and decoded thumbnails");
                    Click(window, Find<Button>(page, "Choose.1"));
                    await SettleAsync(host, window);
                    check(page.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == Of("已选 2 张", "2 selected")), "manual join bar reflects selection order");
                    Renders.Save(page, output, "join" + suffix);
                    foreach (var tab in new[] { "Pins", "Clipboard", "Keys", "Recent" })
                    {
                        Click(window, Find<Button>(page, "Page." + tab));
                        await SettleAsync(host, window);
                        await Task.Delay(225);
                        if (tab == "Clipboard")
                        {
                            Click(window, Find<Button>(page, "ClipboardStar.1"));
                            await session.Clipboard.FavoritesReady;
                            await SettleAsync(host, window);
                            check(session.Clipboard.History.StarCount == 1 && session.Clipboard.History.IsStarred(Clip.Plain("#096D65")) &&
                                Directory.GetFiles(Path.Combine(root, "clipboard-favorites"), "*.txt").Length == 1,
                                "a workspace star saves the selected color and updates its count");
                        }
                        Renders.Save(page, output, "hub-" + tab.ToLowerInvariant() + suffix);
                        if (tab == "Clipboard")
                        {
                            Click(window, Find<Button>(page, "ClipboardStarred"));
                            await SettleAsync(host, window);
                            check(page.GetVisualDescendants().OfType<Button>().Count(button =>
                                    AutomationProperties.GetAutomationId(button)?.StartsWith("Framelet.ClipboardStar.") == true) == 1 &&
                                !Find<Button>(page, "ClearClipboard").IsEffectivelyEnabled, "the workspace filters saved items and protects hidden recent entries");
                            Click(window, Find<Button>(page, "ClipboardCopy.0"));
                            await SettleAsync(host, window);
                            check(await window.Clipboard!.TryGetTextAsync() == "#096D65" && session.Clipboard.History.StarCount == 1,
                                "copying a workspace favorite promotes it without losing its star");
                            Click(window, Find<Button>(page, "ClipboardStarred"));
                            await SettleAsync(host, window);
                            Click(window, Find<Button>(page, "ClearClipboard"));
                            await SettleAsync(host, window);
                            Click(window, Find<Button>(page, "ClearClipboard"));
                            await SettleAsync(host, window);
                            check(session.Clipboard.History.Items is [{ Text: "#096D65" }], "workspace clear leaves the local favorite available");
                        }
                    }
                    Click(window, Find<Button>(page, "Palette.Peach"));
                    await SettleAsync(host, window);
                    check(settings.Palette == PaletteChoice.Peach && !ReferenceEquals(launch, Find<Button>(page, "Launch.Capture")),
                        "quick palette control applies preferences to the current workspace");
                    var firstTheme = settings.Theme;
                    Click(window, Find<Button>(page, "CycleTheme"));
                    await SettleAsync(host, window);
                    check(settings.Theme != firstTheme, "the day, night and host-theme switch updates live preferences");
                    settings.Theme = firstTheme;
                    settings.Palette = PaletteChoice.Mint;
                    window.Width = 472;
                    await Task.Delay(465);
                    await SettleAsync(host, window);
                    Renders.Save(page, output, "home-narrow" + suffix);
                    var first = Find<Button>(page, "Launch.Capture");
                    var next = Find<Button>(page, "Launch.Ask");
                    check(first.TranslatePoint(default, page)?.Y < next.TranslatePoint(default, page)?.Y && first.Bounds.Width >= 400,
                        "narrow host stacks launch controls without horizontal scrolling");
                    Click(window, Find<Button>(page, "Page.Clipboard"));
                    await SettleAsync(host, window);
                    await Task.Delay(275);
                    Renders.Save(page, output, "hub-clipboard-narrow" + suffix);
                    var remove = Find<Button>(page, "ClipboardRemove.0");
                    check(remove.TranslatePoint(new Point(remove.Bounds.Width, 0), page) is { X: <= 472 } &&
                        Find<Button>(page, "ClipboardStarred").Bounds.Width > 60, "narrow clipboard workspace keeps star filter and row actions in bounds");
                    Click(window, remove);
                    await session.Clipboard.FavoritesReady;
                    await SettleAsync(host, window);
                    check(session.Clipboard.History.StarCount == 0 && !Directory.EnumerateFiles(Path.Combine(root, "clipboard-favorites")).Any(),
                        "workspace removal deletes the saved copy");
                    if (!chinese) await CaptureWithPopupAsync(host, session, check);
                }
                finally { window.Close(); }
            }
        }
        finally { LocaleManager.CurrentLocale = previous; }
    }

    private static async Task CaptureWithPopupAsync(IModTestContext host, FrameletSession session, Action<bool, string> check)
    {
        session.Settings.ShouldDismissClipboard = false;
        ClipboardPicker? popup = null;
        EditorWindow? editor = null;
        ScrollWindow? scroll = null;
        using var hook = Window.WindowOpenedEvent.AddClassHandler<Window>((win, _) =>
        {
            if (win is ClipboardPicker picker) popup = picker;
            if (win is EditorWindow overlay) editor = overlay;
            if (win is ScrollWindow bar) scroll = bar;
        }, RoutingStrategies.Direct, true);
        session.Execute(Command.PinHistory);
        await host.DrainUIAsync();
        check(popup is { IsVisible: true }, "persistent clipboard popup opens before the capture test");
        session.Execute(Command.Capture);
        check(session.IsCapturing && popup is { IsVisible: false }, "starting a capture immediately removes clipboard history from the desktop");
        session.Execute(Command.PasteHistory);
        for (var i = 0; i < 60 && editor is null; i++) { await Task.Delay(30); await host.DrainUIAsync(); }
        check(editor is { IsVisible: true, Topmost: true } && popup is { IsVisible: false },
            "a second history request cannot race into a pending screen grab");
        if (editor is not null)
        {
            await SettleAsync(host, editor);
            var crop = new Box(90, 100, 600, 312);
            var canvas = Find<PixelCanvas>(editor, "Canvas");
            canvas.Select(crop);
            canvas.SetText(new(120, 162), -1, "anchor");
            var original = editor;
            session.Execute(Command.Scroll);
            for (var i = 0; i < 100 && scroll is null; i++) { await Task.Delay(25); await host.DrainUIAsync(); }
            check(scroll is { IsVisible: true } && !original.IsVisible && session.IsCapturing,
                "the scroll shortcut starts from an existing annotated selection after the overlay retires");
            if (scroll is not null)
            {
                session.Execute(Command.Capture);
                for (var i = 0; i < 100 && ReferenceEquals(original, editor); i++) { await Task.Delay(25); await host.DrainUIAsync(); }
                var result = Find<PixelCanvas>(editor!, "Canvas");
                check(editor!.DesktopBounds is null && result.Scene.Crop == new Box(0, 0, 600, 312) &&
                    result.Scene.Marks is [{ Text: "anchor", A.X: 30, A.Y: 62 }] && result.Style.Enabled,
                    "F1 finishes with the original editable text in crop coordinates and the final corner treatment intact");
            }
        }
        editor?.Close();
        if (popup is { IsVisible: true }) popup.Close();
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
            var settings = host.Services.GetRequiredService<Settings>();
            var previous = settings.Model.SelectedCustomAssistant;
            var titles = settings.ChatWindow.AutomaticallyGenerateTitle;
            var fixture = new CustomAssistant { Name = "Controlled vision", IsToolCallEnabled = false,
                Configuration = new AdvancedAssistantConfiguration { ModelId = "in-process-image", InputModalities = Modalities.Text | Modalities.Image,
                    OutputModalities = Modalities.Text, ContextLimit = 8192, OutputLimit = 512 } };
            var transport = (OfflineVision)host.Services.GetRequiredService<IModelSessionFactory>();
            var chats = host.Services.GetRequiredService<IChatContextManager>();
            var requests = transport.Requests;
            var before = chats.Current;
            settings.Model.CustomAssistants.Add(fixture);
            settings.Model.SelectedCustomAssistant = fixture;
            try
            {
                // The host can issue a concurrent, text-only title request through
                // the same offline transport. Count only explicit image submissions.
                settings.ChatWindow.AutomaticallyGenerateTitle = false;
                Click(window, Find<Button>(page, "Launch.Ask"));
                await WaitAsync(() => opened.Any(w => w.GetType().Name == "EditorWindow" && w.IsVisible));
                var ask = opened.Last(w => w.GetType().Name == "EditorWindow");
                await SettleAsync(host, ask);
                check(ask.Topmost && ask.WindowDecorations == WindowDecorations.None && ask.ClientSize == new Size(1280, 720),
                    "the packaged F2 route covers the virtual desktop with a frameless frozen selection");
                CanvasChecks.Drag(ask, new(120, 100), new(700, 450));
                await WaitAsync(() => ask.GetVisualDescendants().OfType<TextBox>().Any(t => AutomationProperties.GetAutomationId(t) == "Framelet.Question"));
                await SettleAsync(host, ask);
                check(chats.Current == before && transport.Requests == requests, "dragging a selection opens review without a chat side effect");
                Find<TextBox>(ask, "Question").Text = "Describe just this frozen image.";
                await SettleAsync(host, ask);
                Find<TextBox>(ask, "Question").RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
                await WaitAsync(() => !ask.IsVisible && transport.Requests > requests && !chats.Current.IsBusy);
                var photos = transport.Received!.Contents.OfType<Microsoft.Extensions.AI.DataContent>().ToArray();
                check(transport.Requests == requests + 1 && photos.Length == 1,
                    $"one Enter delivers exactly one image request ({transport.Requests - requests} requests, {photos.Length} images)");
                var photo = photos.Single();
                using var actual = Pixels.Decode(photo.Data.ToArray());
                using var original = PixelChecks.Pattern(1280, 720);
                var inset = FrameStyle.SuggestedPadding(580, 350);
                check(actual.Width == 580 + inset * 2 && actual.Height == 350 + inset * 2 && actual.GetPixel(0, 0).Alpha == 0 &&
                    actual.GetPixel(actual.Width - 1, actual.Height - 1).Alpha == 0 && actual.GetPixel(300, 350 + inset).Alpha is > 0 and < 120 &&
                    actual.GetPixel(33 + inset, 33 + inset) == original.GetPixel(153, 133) &&
                    actual.GetPixel(540 + inset, 310 + inset) == original.GetPixel(660, 410) && transport.Received.Text.Contains("Describe just this frozen image."),
                    "the packaged F2 flow passes only the chosen content, its soft frame and typed question to the vision transport");
                var saved = chats.Current.Data.SelectedNodes.Select(n => n.Message).OfType<UserChatMessage>().Last();
                check(saved.Attachments is ChatAttachment[] { Length: 1 } && saved.Attachments[0] is FileAttachment { IsImage: true },
                    "a retained chat contains no mod-defined attachment collection after hot unload");
                check(chats.Current != before && chats.Current.Data.SelectedNodes[^1].Message is AssistantChatMessage
                    { Spans: [AssistantChatMessageReasoningSpan, AssistantChatMessageTextSpan], UsageDetails.ReasoningTokenCount: 16 },
                    "Enter in the packaged editor ends in a native temporary chat with reasoning, usage and answer");
                await SettleAsync(host, window);

                var reviewed = chats.Current;
                Click(window, Find<Button>(page, "Launch.Capture"));
                await WaitAsync(() => opened.Any(w => w.GetType().Name == "EditorWindow" && w.IsVisible));
                var quick = opened.Last(w => w.GetType().Name == "EditorWindow");
                await SettleAsync(host, quick);
                CanvasChecks.Drag(quick, new(120, 100), new(700, 450));
                var tools = Find<Border>(quick, "Tools");
                await AppearanceChecks.UntilAsync(host, () => tools.IsEffectivelyVisible && tools.Opacity == 1 && tools.Bounds.Width > 0);
                Click(quick, Find<Button>(quick, "Ask"));
                await SettleAsync(host, quick);
                check(QuickAskChecks.IsOpen(quick) && quick.Topmost && chats.Current == reviewed && transport.Requests == requests + 1,
                    "the packaged capture opens the Ask menu without creating a conversation");
                Click(quick, Find<Button>(quick, "QuickAsk.Ocr"));
                await WaitAsync(() => !quick.IsVisible && transport.Requests > requests + 1 && !chats.Current.IsBusy);
                var transcription = transport.Received!;
                check(transport.Requests == requests + 2 && chats.Current != reviewed && chats.Current.Data.Metadata.IsTemporary &&
                    transcription.Text.Contains(Prompts.Compose(Recipe.Ocr, new FrameletSettings(), actual.Width, actual.Height)) &&
                    transcription.Contents.OfType<Microsoft.Extensions.AI.DataContent>().Single().Data.Span.SequenceEqual(photo.Data.Span),
                    "one Read text click starts one native chat with the OCR prompt and the exact same cropped PNG as F2");
                await SettleAsync(host, window);
            }
            finally
            {
                settings.ChatWindow.AutomaticallyGenerateTitle = titles;
                settings.Model.SelectedCustomAssistant = previous;
                settings.Model.CustomAssistants.Remove(fixture);
            }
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
            await AppearanceChecks.UntilAsync(host, () => !editor.IsVisible);
            await SettleAsync(host, window);
            check(!editor.IsVisible && pin.IsVisible && Find<Button>(page, "Choose.0").IsVisible,
                "a real selection result becomes a pin and a recent image in the packaged mod");
            var clipboard = window.Clipboard ?? throw new InvalidOperationException("Expected the isolated test clipboard.");
            await clipboard.ClearAsync();
            KeyPress(pin, Key.C);
            for (var i = 0; i < 100 && await clipboard.TryGetBitmapAsync() is null; i++) await Task.Delay(25);
            var margin = FrameStyle.SuggestedPadding(620, 360);
            check((await clipboard.TryGetBitmapAsync())?.PixelSize == new PixelSize(620 + 2 * margin, 360 + 2 * margin),
                "copying a pin writes the final image to the isolated clipboard with just one margin");
            // The SDK sandbox deliberately leaves automatic history off. Change the live clipboard
            // outside the mod, then show that the two global command paths select different items.
            await clipboard.SetTextAsync("#096D65");
            await SettleAsync(host, window);
            Click(window, Find<Button>(page, "Launch.Pin"));
            await WaitAsync(() => opened.Count(w => w.GetType().Name == "PinWindow") == 2);
            var swatch = opened.Last(w => w.GetType().Name == "PinWindow");
            await SettleAsync(host, swatch);
            var pinSurface = Find<Border>(swatch, "PinSurface");
            await AppearanceChecks.UntilAsync(host, () => pinSurface.Opacity == 1 && (pinSurface.RenderTransform?.Value.IsIdentity ?? true));
            using (var render = new RenderTargetBitmap(PixelSize.FromSize(pinSurface.Bounds.Size, 1), new Vector(96, 96)))
            {
                render.Render(pinSurface);
                using var card = Pixels.FromAvalonia(render);
                check(card.GetPixel(25, 30) == SKColor.Parse("#096D65") && await clipboard.TryGetTextAsync() == "#096D65",
                    "F3 pins the live clipboard color, not the first image in history");
            }
            swatch.Close();
            await SettleAsync(host, window);
            Click(window, Find<Button>(page, "Page.Clipboard"));
            await SettleAsync(host, window);
            Click(window, Find<Button>(page, "OpenPinHistory"));
            await WaitAsync(() => opened.Any(w => w.GetType().Name == "ClipboardPicker"));
            var history = opened.Last(w => w.GetType().Name == "ClipboardPicker");
            await SettleAsync(host, history);
            KeyPress(history, Key.S, KeyModifiers.Control);
            await WaitAsync(() => page.GetVisualDescendants().OfType<Button>().Any(button =>
                AutomationProperties.GetAutomationId(button) == "Framelet.ClipboardStar.0" &&
                button.GetVisualDescendants().OfType<Tabler.Avalonia.TablerIcon>().Any(icon => icon.IsFilled)));
            var favorites = Path.Combine(host.GetModDataDirectory(HostChecks.Id), "clipboard-favorites");
            check(Directory.GetFiles(favorites, "*.png").Length == 1 && await clipboard.TryGetTextAsync() == "#096D65",
                "the packaged picker saves its selected image in the host mod directory without overwriting the clipboard");
            KeyPress(history, Key.Enter);
            await WaitAsync(() => opened.Count(w => w.GetType().Name == "PinWindow" && w.IsVisible) == 2);
            var previousPin = opened.Last(w => w.GetType().Name == "PinWindow");
            check(!history.IsVisible && previousPin.Width == pin.Width && previousPin.Height == pin.Height &&
                await clipboard.TryGetTextAsync() == "#096D65", "Shift+F3 pins the selected older image and leaves the current clipboard untouched");
            Click(window, Find<Button>(page, "Quick.Region"));
            await WaitAsync(() => opened.Any(w => w.GetType().Name == "EditorWindow" && w.IsVisible));
            await SettleAsync(host, window);
            Click(window, Find<Button>(page, "OpenPinHistory"));
            await WaitAsync(() => opened.Any(w => w.GetType().Name == "ClipboardPicker" && w.IsVisible));
            var looking = opened.Last(w => w.GetType().Name == "ClipboardPicker");
            await SettleAsync(host, looking);
            KeyPress(looking, Key.F4);
            var hovered = Find<Button>(page, "OpenPinHistory");
            ToolTip.SetShowDelay(hovered, 35);
            var center = hovered.TranslatePoint(new Rect(hovered.Bounds.Size).Center, window)!.Value;
            window.MouseMove(new Point(2, 2));
            window.MouseMove(center);
            await WaitAsync(() => ToolTip.GetIsOpen(hovered));
            check(hovered.IsPointerOver && ToolTip.GetIsOpen(hovered), "the last workspace tooltip is still open when unloading starts");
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

    public static async Task CheckRestoredFavoriteAsync(IModTestContext host, Action<bool, string> check)
    {
        var main = host.Services.GetRequiredService<MainViewModel>();
        var page = (Control)main.Items.Single(i => i.Tag as string == HostChecks.Id).Route!;
        var window = new Window { Width = 1050, Height = 765, Content = page };
        window.Show();
        try
        {
            await SettleAsync(host, window);
            Click(window, Find<Button>(page, "Page.Clipboard"));
            await SettleAsync(host, window);
            Click(window, Find<Button>(page, "ClipboardStarred"));
            await AppearanceChecks.UntilAsync(host, () => page.GetVisualDescendants().OfType<Button>().Any(button =>
                AutomationProperties.GetAutomationId(button) == "Framelet.ClipboardCopy.0"));
            await SettleAsync(host, window);
            var clipboard = window.Clipboard ?? throw new InvalidOperationException("Expected the isolated test clipboard.");
            var directory = Path.Combine(host.GetModDataDirectory(HostChecks.Id), "clipboard-favorites");
            var saved = await File.ReadAllBytesAsync(Directory.GetFiles(directory, "*.png").Single());
            using var expected = Pixels.Decode(saved);
            check(await clipboard.TryGetTextAsync() == "#096D65" && !Find<Button>(page, "ClearClipboard").IsEffectivelyEnabled,
                "reloading the packaged mod restores favorites without touching the current clipboard");
            Click(window, Find<Button>(page, "ClipboardCopy.0"));
            for (var i = 0; i < 100 && await clipboard.TryGetBitmapAsync() is null; i++) await Task.Delay(25);
            using var actual = Pixels.FromAvalonia(await clipboard.TryGetBitmapAsync() ?? throw new InvalidDataException("Missing restored image."));
            check(expected.GetPixelSpan().SequenceEqual(actual.GetPixelSpan()), "copy from the reloaded ZIP restores every pixel of the saved image");
            await SettleAsync(host, window);
            Click(window, Find<Button>(page, "ClipboardRemove.0"));
            await AppearanceChecks.UntilAsync(host, () => !Directory.EnumerateFiles(directory).Any());
            await SettleAsync(host, window);
            check(!page.GetVisualDescendants().OfType<Button>().Any(button => AutomationProperties.GetAutomationId(button) == "Framelet.ClipboardStar.0"),
                "removing the restored item in the packaged workspace clears its file and row");
        }
        finally { window.Content = null; window.Close(); await host.DrainUIAsync(); }
    }
}
