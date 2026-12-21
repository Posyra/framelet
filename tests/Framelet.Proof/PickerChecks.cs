using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Everywhere.I18N;
using Everywhere.Interop;
using Everywhere.Modding.Testing;
using Posyra.Framelet.Core;
using Posyra.Framelet.Platform;
using Posyra.Framelet.Services;
using Posyra.Framelet.Views;
using SkiaSharp;
using static Posyra.Framelet.Core.Tr;

namespace Posyra.Framelet.Proof;

internal static class PickerChecks
{
    public static async Task SettleAsync(IModTestContext host, Window window)
    {
        await host.DrainUIAsync();
        await Task.Delay(55);
        await host.DrainUIAsync();
        window.UpdateLayout();
    }

    public static T Find<T>(Control root, string id) where T : Control => root.GetVisualDescendants().OfType<T>()
        .First(t => AutomationProperties.GetAutomationId(t) == "Framelet." + id);

    public static void KeyPress(Window window, Key key, KeyModifiers modifiers = default)
    {
        window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers });
    }

    public static void Click(Window window, Control control)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)
            ?? throw new InvalidOperationException("Control is not attached to this window.");
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        // MouseUp may hand off to another window and retire this native peer. A
        // headless MouseMove pumps pending close callbacks before dispatching the
        // move, even if IsVisible was true just before it. End the gesture here.
        window.MouseUp(point, MouseButton.Left);
    }

    public static async Task RunAsync(IModTestContext host, string output, Action<bool, string> check)
    {
        await PickerInputChecks.RunAsync(host, check);
        var previous = LocaleManager.CurrentLocale;
        var owner = new Window();
        owner.Show();
        try
        {
            using var bitmap = Pixels.Decode(await File.ReadAllBytesAsync("tests/fixtures/coast.png"));
            var picture = Clip.Picture(bitmap);
            var originalTime = new DateTimeOffset(2026, 11, 5, 11, 42, 0, TimeSpan.FromHours(8)).ToLocalTime();
            foreach (var chinese in new[] { false, true })
            {
                LocaleManager.CurrentLocale = chinese ? LocaleName.ZhHans : LocaleName.En;
                var settings = new FrameletSettings { ClipboardMinutes = 0, Motion = MotionChoice.Full, Theme = chinese ? ThemeChoice.Dark : ThemeChoice.Light };
                var root = Path.Combine(host.DataDirectory, chinese ? "picker-zh" : "picker-en");
                await using var shelf = new ClipboardShelf(owner.Clipboard ?? throw new InvalidOperationException(), settings, root, () => 1, () => false);
                shelf.Configure();
                var entries = new[]
                {
                    Clip.Plain(Of("海岸线拍摄计划 · 第 3 版", "Coastal photo brief · Revision 3")),
                    picture,
                    Clip.Plain("#096D65"),
                    Clip.Plain(Of("在小镇东边的观景台碰头，记得带上三脚架。", "Meet at the eastern lookout and bring a tripod.")),
                    Clip.Plain("rgb(241, 115, 81)"),
                    Clip.Plain(Of("出发时间 07:45  ·  行程 42 分钟", "Depart 07:45  ·  Journey time 42 minutes")),
                    Clip.Plain("summer-railway / references / coast"), Clip.Plain("#E9DCC1")
                };
                for (var i = entries.Length - 1; i >= 0; i--) shelf.History.Remember(entries[i] with { Time = originalTime.AddMinutes(-i * 4) });
                if (!chinese) await DismissalAsync(owner, shelf, settings, host, check);
                var picker = new ClipboardPicker(shelf, settings, chinese ? ClipAction.Pin : ClipAction.Paste);
                check(picker.Content is Control { Opacity: > 0 and < 1, RenderTransform.Value.IsIdentity: false },
                    "the clipboard surface is primed before native Show");
                picker.Show();
                await SettleAsync(host, picker);
                var surface = Find<Border>(picker, "ClipboardChooser");
                check(surface.GetVisualDescendants().OfType<ScrollViewer>().Any(s => !ShadUI.ScrollViewerAssist.GetIsScrollEdgeFadeEnabled(s)),
                    "clipboard history uses a native scroll surface without toggling an edge mask");
                var input = Find<TextBox>(picker, "SearchHistory").GetVisualDescendants().OfType<TextPresenter>().First();
                input.PreeditText = "jian tie";
                KeyPress(picker, Key.Down);
                KeyPress(picker, Key.Enter);
                KeyPress(picker, Key.Escape);
                check(picker.IsVisible && !picker.Completion.IsCompleted, "choosing an IME candidate never pastes or dismisses clipboard history");
                input.PreeditText = null;
                var row = Find<Button>(picker, "HistoryRow.0");
                var results = Find<Panel>(picker, "HistoryResults");
                check(settings.IsLightweightClipboard && row.Bounds.Width > 315 && row.Bounds.Height is >= 28 and <= 36 &&
                    surface.Bounds.Height <= 380 && surface.Bounds.Width <= 380 && results.Bounds.Height >= 250,
                    $"the default popup fits seven full rows in a small surface ({surface.Bounds.Size}, rows {results.Bounds.Height:0})");
                KeyPress(picker, Key.Down);
                await SettleAsync(host, picker);
                KeyPress(picker, Key.S, KeyModifiers.Control);
                await shelf.FavoritesReady;
                await SettleAsync(host, picker);
                check(shelf.History.IsStarred(picture) && !shelf.HasFavoriteError &&
                    Directory.GetFiles(Path.Combine(root, "clipboard-favorites"), "*.png").Length == 1,
                    "the keyboard shortcut saves the selected image to the isolated profile");
                await Task.Delay(185);
                Renders.Save(surface, output, chinese ? "clipboard.zh-Hans" : "clipboard", 2);
                await HoverAsync(host, picker, output, chinese, true, check);
                KeyPress(picker, Key.F4);
                await SettleAsync(host, picker);
                var browser = picker.GetVisualDescendants().OfType<ClipboardBrowser>().Single();
                await browser.PreviewReady.WaitAsync(TimeSpan.FromSeconds(4));
                await SettleAsync(host, picker);
                check(Find<Image>(picker, "LookPicture").Source is Avalonia.Media.Imaging.Bitmap { PixelSize.Width: 1280 },
                    "quick look upgrades the thumbnail to a bounded high-resolution image");
                await Task.Delay(170);
                Renders.Save(surface, output, chinese ? "look.zh-Hans" : "look", 2);
                KeyPress(picker, Key.Down);
                await SettleAsync(host, picker);
                check(Find<Border>(picker, "LookSwatch").IsEffectivelyVisible, "quick look follows arrow keys to a swatch");
                KeyPress(picker, Key.Down);
                await SettleAsync(host, picker);
                check(Find<TextBlock>(picker, "LookText").Text == entries[3].Text, "quick look preserves the note contents");
                KeyPress(picker, Key.Up);
                KeyPress(picker, Key.Up);
                KeyPress(picker, Key.Down);
                await browser.PreviewReady.WaitAsync(TimeSpan.FromSeconds(4));
                await SettleAsync(host, picker);
                check(Find<Border>(picker, "LookSwatch").IsEffectivelyVisible && !picker.GetVisualDescendants().OfType<Image>().Any(i =>
                    AutomationProperties.GetAutomationId(i) == "Framelet.LookPicture"), "a delayed photo cannot replace the next swatch preview");
                KeyPress(picker, Key.Escape);
                await SettleAsync(host, picker);
                check(picker.IsVisible && Find<Button>(picker, "HistoryRow.0").IsEffectivelyVisible, "Escape exits preview before closing the picker");
                Click(picker, Find<Button>(picker, "Starred"));
                await SettleAsync(host, picker);
                check(picker.GetVisualDescendants().OfType<Button>().Count(b => AutomationProperties.GetAutomationId(b)?.StartsWith("Framelet.HistoryRow.") == true) == 1,
                    "favorite filter shows only the saved entry");
                KeyPress(picker, Key.Enter);
                var picked = await picker.Completion.WaitAsync(TimeSpan.FromSeconds(2));
                check(picked?.Item.Id == picture.Id && picked.Action == (chinese ? ClipAction.Pin : ClipAction.Paste), "arrows and Enter return the selected image and requested action");
                await LayoutsAsync(shelf, settings, host, output, chinese, picture, check);
                var filtered = new ClipboardPicker(shelf, settings, ClipAction.Paste);
                filtered.Show();
                await SettleAsync(host, filtered);
                Find<TextBox>(filtered, "SearchHistory").Text = "#096D";
                await SettleAsync(host, filtered);
                KeyPress(filtered, Key.Enter, KeyModifiers.Shift);
                check(await filtered.Completion.WaitAsync(TimeSpan.FromSeconds(2)) is { Item.Text: "#096D65", Action: ClipAction.Pin }, "search followed by Shift+Enter pins the matching swatch");
                var switched = new ClipboardPicker(shelf, settings, ClipAction.Pin);
                switched.Show();
                await SettleAsync(host, switched);
                Find<TextBox>(switched, "SearchHistory").Text = "#096D";
                await SettleAsync(host, switched);
                switched.ShowMode(ClipAction.Paste);
                KeyPress(switched, Key.Enter);
                check(await switched.Completion.WaitAsync(TimeSpan.FromSeconds(2)) is { Item.Text: "#096D65", Action: ClipAction.Paste },
                    "reusing the other shortcut switches a live picker without losing its search");
                var clicked = new ClipboardPicker(shelf, settings, ClipAction.Pin) { Width = 400, Height = 372 };
                clicked.Show();
                await SettleAsync(host, clicked);
                Click(clicked, Find<Button>(clicked, "HistoryFilter.Image"));
                await SettleAsync(host, clicked);
                Click(clicked, Find<Button>(clicked, "HistoryRow.0"));
                check((await clicked.Completion.WaitAsync(TimeSpan.FromSeconds(2)))?.Item.Id == picture.Id, "image filter and pointer selection work at minimum width");
                await FavoritesAsync(host, shelf, settings, picture, root, output, chinese, check);
            }
        }
        finally { LocaleManager.CurrentLocale = previous; owner.Close(); }
        static Task<bool> Verified(CancellationToken _) => Task.FromResult(true);
        using var target = new Focus();
        check(!await target.PasteAsync(() => false, Verified, default) && target.Sent == 0, "a newer clipboard write prevents a paste gesture");
        target.CanRestore = false;
        check(!await target.PasteAsync(() => true, Verified, default) && target.Sent == 0, "no paste into a different active app");
        target.CanRestore = true;
        check(!await target.PasteAsync(() => true, _ => Task.FromResult(false), default) && target.Sent == 0,
            "clipboard content is checked after the target returns");
        check(!await target.PasteAsync(() => true, _ => { target.HasFocus = false; return Task.FromResult(true); }, default) && target.Sent == 0,
            "moving focus during clipboard verification cancels paste");
        target.HasFocus = true;
        check(await target.PasteAsync(() => true, Verified, default) && target.Sent == 1, "one explicit selection produces exactly one paste gesture");
    }

    private static async Task FavoritesAsync(IModTestContext host, ClipboardShelf shelf, FrameletSettings settings, Clip picture,
        string root, string output, bool chinese, Action<bool, string> check)
    {
        var directory = Path.Combine(root, "clipboard-favorites");
        settings.IsLightweightClipboard = false;
        settings.Motion = MotionChoice.Off;
        var picker = new ClipboardPicker(shelf, settings, ClipAction.Paste);
        picker.Show();
        try
        {
            async Task Settle()
            {
                await shelf.FavoritesReady;
                await SettleAsync(host, picker);
            }
            void Press(string name) => Click(picker, Find<Button>(picker, name));
            await Settle();
            Press("Star.0");
            await Settle();
            check(shelf.History.StarCount == 2 && Find<TextBlock>(picker, "ClipboardCount").Text == Of("8 条 · 已收藏 2 条", "8 items · 2 saved locally"),
                "the detailed list reflects a saved favorite without closing or losing the query");
            Press("ClearHistory");
            await Settle();
            check(Find<TextBlock>(picker, "HistoryStatus").Text?.Contains(Of("保留收藏", "Favorites stay")) == true,
                "clear explicitly tells the user that favorites remain on disk");
            KeyPress(picker, Key.Escape);
            await Settle();
            check(shelf.History.Items.Count == 8, "Escape cancels clear without discarding history");
            Press("ClearHistory");
            await Settle();
            Press("ClearHistory");
            await Settle();
            check(shelf.History.Items.Count == 2 && shelf.History.StarCount == 2 && Directory.GetFiles(directory).Length == 2,
                "confirmed picker clear keeps exactly the two favorites");
            Press("Starred");
            await Settle();
            check(!Find<Button>(picker, "ClearHistory").IsEffectivelyEnabled, "history clear is disabled while showing favorites only");
            Renders.Save(Find<Border>(picker, "ClipboardChooser"), output, chinese ? "favorites.zh-Hans" : "favorites", 1.5);
            KeyPress(picker, Key.F4);
            await Settle();
            Press("PreviewStar");
            await Settle();
            check(shelf.History.StarCount == 1 && shelf.History.IsStarred(picture) && !Directory.EnumerateFiles(directory, "*.txt").Any() &&
                Find<Image>(picker, "LookPicture").IsEffectivelyVisible, "unstarring in preview removes the file and advances to the next saved item");
            KeyPress(picker, Key.Delete);
            await Settle();
            check(shelf.History.StarCount == 0 && shelf.History.Items.Count == 1 && !Directory.EnumerateFiles(directory).Any() && picker.IsVisible,
                "Delete on the last favorite removes its file and safely leaves preview");
            Press("Starred");
            await Settle();
            Directory.Delete(directory);
            File.WriteAllText(directory, "unavailable");
            KeyPress(picker, Key.S, KeyModifiers.Meta);
            await Settle();
            check(Find<TextBlock>(picker, "HistoryStatus").Text?.Contains(Of("保存失败", "Couldn’t save")) == true && shelf.History.StarCount == 0,
                "the picker presents an actionable write error in the active language");
            File.Delete(directory);
            KeyPress(picker, Key.S, KeyModifiers.Meta);
            await Settle();
            check(shelf.History.StarCount == 1 && !shelf.HasFavoriteError, "Command+S retries a failed save without closing the picker");
            Press("RemoveHistory.0");
            await Settle();
            check(shelf.History.Items.Count == 0 && !Directory.EnumerateFiles(directory).Any(), "pointer removal deletes the corresponding saved text");
        }
        finally { picker.Close(); await picker.PreviewReady; }
    }

    private static async Task HoverAsync(IModTestContext host, ClipboardPicker picker, string output, bool chinese,
        bool lightweight, Action<bool, string> check)
    {
        var browser = picker.GetVisualDescendants().OfType<ClipboardBrowser>().Single();
        var search = Find<TextBox>(picker, "SearchHistory");
        var focused = search.IsFocused;
        var image = picker.GetVisualDescendants().OfType<Button>().Single(row =>
            AutomationProperties.GetAutomationId(row)?.StartsWith("Framelet.HistoryRow.") == true &&
            row.GetVisualDescendants().OfType<Image>().Any());
        var anchor = image.TranslatePoint(new Point(52, image.Bounds.Height / 2), picker)!.Value;
        var away = search.TranslatePoint(new Point(8, 8), picker)!.Value;
        Popup? preview = null;
        using var watch = Popup.IsOpenProperty.Changed.AddClassHandler<Popup>((popup, _) =>
        {
            if (popup is { IsOpen: true, Child: Border c } && AutomationProperties.GetAutomationId(c) == "Framelet.HoverPreview")
                preview = popup;
        });
        picker.MouseMove(anchor);
        picker.MouseMove(away);
        await Task.Delay(210);
        await host.DrainUIAsync();
        check(preview is null, "passing over an image does not flash a stale preview");
        picker.MouseMove(anchor);
        await AppearanceChecks.UntilAsync(host, () => preview is { IsOpen: true });
        await browser.PreviewReady.WaitAsync(TimeSpan.FromSeconds(5));
        await SettleAsync(host, picker);
        var card = (Border)preview!.Child!;
        var picture = Find<Image>(card, "HoverImage");
        check(preview is { IsHitTestVisible: false, TakesFocusFromNativeControl: false } && search.IsFocused == focused &&
            !picker.Completion.IsCompleted && picture.Source is Avalonia.Media.Imaging.Bitmap { PixelSize.Width: 960 } &&
            picture.Stretch == Avalonia.Media.Stretch.Uniform && card.Bounds.Width > 182 &&
            picture.Bounds.Width <= card.Bounds.Width - 18 && picture.Bounds.Height <= card.Bounds.Height - 38,
            $"{(lightweight ? "compact" : "detailed")} hover shows a bounded, uncropped image without changing input or choosing it ({card.Bounds.Size})");
        if (lightweight)
        {
            await Task.Delay(140);
            Renders.Save(card, output, chinese ? "hover.zh-Hans" : "hover", 2);
        }
        picker.MouseMove(away);
        await SettleAsync(host, picker);
        check(preview is { IsOpen: false, Child: null, PlacementTarget: null }, "leaving the row releases the image and popup target");
        picker.MouseMove(anchor);
        await AppearanceChecks.UntilAsync(host, () => preview is { IsOpen: true });
        KeyPress(picker, Key.Left);
        await browser.PreviewReady;
        check(preview is { IsOpen: false, Child: null } && !picker.Completion.IsCompleted,
            "keyboard navigation cancels hover while an image upgrade is pending");
        picker.MouseMove(away);
    }

    private static async Task LayoutsAsync(ClipboardShelf shelf, FrameletSettings settings, IModTestContext host,
        string output, bool chinese, Clip picture, Action<bool, string> check)
    {
        var popup = new ClipboardPicker(shelf, settings, ClipAction.Pin);
        popup.Show();
        await SettleAsync(host, popup);
        var search = Find<TextBox>(popup, "SearchHistory");
        var cached = Find<Image>(popup, "HistoryThumbnail").Source;
        search.Text = picture.Width.ToString();
        await SettleAsync(host, popup);
        // A headless pointer gesture pumps the compositor before MouseUp returns.
        // Observe launch in the actual Click event and check focus again at rest.
        var toggle = Find<Button>(popup, "HistoryLayout");
        var started = false;
        var focused = false;
        void OnClick(object? sender, RoutedEventArgs args)
        {
            started = popup.IsResizing;
            focused = search.IsFocused;
        }
        toggle.Click += OnClick;
        try { Click(popup, toggle); }
        finally { toggle.Click -= OnClick; }
        check(started, $"changing history density starts a native resize ({LocaleManager.CurrentLocale})");
        await AppearanceChecks.UntilAsync(host, () => !popup.IsResizing);
        await SettleAsync(host, popup);
        check(focused && search.IsFocused,
            $"the history search has focus at resize launch and completion (start {focused}, end {search.IsFocused})");
        check(ReferenceEquals(cached, Find<Image>(popup, "HistoryThumbnail").Source),
            "filtering and switching layouts reuse the decoded thumbnail");
        check(popup.ClientSize.Width >= 500 && popup.ClientSize.Height >= 540 && search.Text == picture.Width.ToString() &&
            Find<Button>(popup, "HistoryRow.0").Bounds.Height >= 50 && settings.IsLightweightClipboard,
            "expansion preserves search and leaves the next invocation small");
        KeyPress(popup, Key.E, KeyModifiers.Control);
        await Task.Delay(30);
        KeyPress(popup, Key.E, KeyModifiers.Control);
        KeyPress(popup, Key.E, KeyModifiers.Control);
        await AppearanceChecks.UntilAsync(host, () => !popup.IsResizing);
        await SettleAsync(host, popup);
        check(popup.ClientSize.Width == settings.ClipboardPopupWidth && search.Text == picture.Width.ToString(),
            "the layout shortcut collapses the same results");
        KeyPress(popup, Key.Enter);
        KeyPress(popup, Key.Enter, KeyModifiers.Shift);
        check(!popup.Completion.IsCompleted && !Find<Border>(popup, "ClipboardChooser").IsHitTestVisible,
            "choosing an item disables hit testing immediately while the window recedes");
        check(await popup.Completion.WaitAsync(TimeSpan.FromSeconds(2)) is { Item.Id: var chosen, Action: ClipAction.Pin } && chosen == picture.Id,
            "both layouts commit the same item and action");
        var custom = new FrameletSettings { IsLightweightClipboard = false, Theme = settings.Theme };
        var detailed = new ClipboardPicker(shelf, custom, ClipAction.Paste);
        detailed.Show();
        await SettleAsync(host, detailed);
        await Task.Delay(175);
        Renders.Save(Find<Border>(detailed, "ClipboardChooser"), output, chinese ? "detailed.zh-Hans" : "detailed", 1.4);
        check(detailed.ClientSize.Width == 520 && Find<Button>(detailed, "HistoryRow.1").Bounds.Height >= 50,
            "choosing detailed history in preferences opens the larger list directly");
        await HoverAsync(host, detailed, output, chinese, false, check);
        detailed.Close();
        custom.IsLightweightClipboard = true;
        custom.IsCompactClipboard = true;
        custom.ClipboardPopupRows = 1;
        custom.ClipboardPopupWidth = 120;
        var tiny = new ClipboardPicker(shelf, custom, ClipAction.Pin);
        tiny.Show();
        await SettleAsync(host, tiny);
        await Task.Delay(170);
        var area = Find<Panel>(tiny, "HistoryResults");
        check(custom.ClipboardPopupRows == 4 && tiny.ClientSize.Width == 320 && area.Bounds.Height >= 122 &&
            Find<Button>(tiny, "HistoryRow.3").Bounds.Height == 29, $"minimum popup supports four dense rows ({area.Bounds.Height:0})");
        foreach (var name in new[] { "HistoryFilter.Color", "CloseHistory", "Starred", "Look", "PinMode", "ClearHistory" })
        {
            var button = Find<Button>(tiny, name);
            var origin = button.TranslatePoint(default, tiny);
            check(origin is { X: >= 0 } && origin.Value.X + button.Bounds.Width <= tiny.Bounds.Width && button.Bounds.Width > 20,
                $"{name} is reachable at minimum popup width");
        }
        Renders.Save(Find<Border>(tiny, "ClipboardChooser"), output, chinese ? "tiny.zh-Hans" : "tiny", 2);
        var first = Find<Button>(tiny, "HistoryRow.0");
        check(!tiny.GetVisualDescendants().OfType<Button>().Any(b => AutomationProperties.GetAutomationId(b) == "Framelet.CopyHistory.0"),
            "the compact list defers hidden row actions until the row is used");
        var location = first.TranslatePoint(new Point(30, 15), tiny) ?? throw new InvalidOperationException();
        tiny.MouseMove(location);
        await Task.Delay(120);
        var copy = Find<Button>(tiny, "CopyHistory.0");
        var second = Find<Button>(tiny, "HistoryRow.1");
        second.Focus();
        await SettleAsync(host, tiny);
        check(Find<Button>(tiny, "Star.1").IsEffectivelyVisible && Find<Button>(tiny, "CopyHistory.1").IsEffectivelyEnabled,
            "keyboard focus also materializes the compact actions");
        check(copy.Parent is StackPanel { IsHitTestVisible: true }, "hover reveals per-item actions without starting a paste");
        Click(tiny, copy);
        check(await tiny.Completion.WaitAsync(TimeSpan.FromSeconds(2)) is { Action: ClipAction.Copy },
            "the inline copy command overrides pin mode without activating the item underneath");
    }

    private static async Task DismissalAsync(Window owner, ClipboardShelf shelf, FrameletSettings settings,
        IModTestContext host, Action<bool, string> check)
    {
        var watcher = new PressWatcher();
        ClipboardPicker Open()
        {
            var popup = new ClipboardPicker(shelf, settings, ClipAction.Paste, watcher: watcher);
            popup.Show();
            return popup;
        }
        var first = Open();
        await SettleAsync(host, first);
        var inside = first.PointToScreen(new Point(28, 70));
        var outside = first.PointToScreen(new Point(-35, 70));
        watcher.Press(inside);
        watcher.Move(outside);
        watcher.Key();
        await Task.Delay(125);
        check(settings.ShouldDismissClipboard && watcher.Running && first.IsVisible,
            "click inside then immediately move outside and type without dismissing history");
        first.Position += new PixelPoint(80, 30);
        inside = first.PointToScreen(new Point(first.ClientSize.Width - 15, 105));
        watcher.Press(inside);
        watcher.Scroll(inside);
        await host.DrainUIAsync();
        check(first.IsVisible, "dismissal uses event coordinates after a move and permits scrolling inside");
        first.Width += 80;
        first.PlatformImpl!.Resize(new Size(first.ClientSize.Width + 80, first.ClientSize.Height), Avalonia.Controls.WindowResizeReason.User);
        await SettleAsync(host, first);
        watcher.Press(first.PointToScreen(new Point(first.ClientSize.Width - 4, 70)));
        watcher.Move(outside);
        await host.DrainUIAsync();
        check(first.IsVisible, "the hit rectangle grows with a resized picker before the next press");
        var input = Find<TextBox>(first, "SearchHistory").GetVisualDescendants().OfType<TextPresenter>().First();
        input.PreeditText = "wen";
        watcher.Press(outside);
        await host.DrainUIAsync();
        check(first.IsVisible, "a non-activating IME click during composition does not cancel the picker");
        input.PreeditText = null;
        watcher.Press(outside);
        watcher.Move(inside);
        check(await first.Completion.WaitAsync(TimeSpan.FromSeconds(2)) is null,
            "a genuine outside press followed by moving back inside dismisses without selecting or pasting");
        check(!watcher.Running, "event observation retires immediately after dismissal");
        var toggled = Open();
        await SettleAsync(host, toggled);
        KeyPress(toggled, Key.Escape);
        toggled.ShowMode(ClipAction.Pin);
        await Task.Delay(162);
        check(toggled.IsVisible && watcher.Running && Find<TextBox>(toggled, "SearchHistory").IsFocused,
            "a shortcut during dismissal revives the same picker, focus and event observation");
        KeyPress(toggled, Key.E, KeyModifiers.Control);
        KeyPress(toggled, Key.Escape);
        toggled.Close();
        check(!toggled.IsResizing && !watcher.Running && await toggled.Completion is null,
            "forced teardown cancels both native resizing and a pending hide without a paste");
        settings.ShouldDismissClipboard = false;
        var persistent = Open();
        await SettleAsync(host, persistent);
        watcher.Press(outside);
        owner.MouseDown(new Point(6, 10), MouseButton.Left);
        owner.MouseUp(new Point(6, 10), MouseButton.Left);
        await Task.Delay(125);
        check(persistent.IsVisible && !watcher.Running, "disabling outside dismissal does not monitor presses or close on other windows");
        settings.ShouldDismissClipboard = true;
        persistent.SetDismissal(true);
        var outsideClicks = 0;
        owner.AddHandler(InputElement.PointerPressedEvent, (_, _) => outsideClicks++, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        owner.MouseDown(new Point(6, 10), MouseButton.Left);
        owner.MouseUp(new Point(6, 10), MouseButton.Left);
        check(await persistent.Completion.WaitAsync(TimeSpan.FromSeconds(2)) is null && outsideClicks == 1,
            "outside clicks still reach their intended window after the preference changes");
    }

    private sealed class PressWatcher : OverlayInputWatcherBase
    {
        public override bool IsSupported => true;
        public bool Running { get; private set; }
        protected override void StartWatching() => Running = true;
        protected override void StopWatching() => Running = false;
        public void Press(PixelPoint point) => HandlePointerPressed(point);
        public void Move(PixelPoint point) => UpdatePointerPosition(point);
        public void Scroll(PixelPoint point) => HandlePointerScrolled(point);
        public void Key() => HandleKeyPressed(false);
    }

    private sealed class Focus : PasteTarget
    {
        public bool CanRestore { get; set; } = true;
        public int Sent { get; private set; }
        protected override bool TryRestore() => CanRestore;
        public bool HasFocus { get; set; } = true;
        protected override bool IsReady() => HasFocus;
        protected override bool SendPaste() { Sent++; return true; }
    }
}
