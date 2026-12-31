using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Everywhere.Interop;
using Everywhere.Modding.Testing;
using Posyra.Framelet.Core;
using Posyra.Framelet.Platform;
using Posyra.Framelet.Services;
using Posyra.Framelet.Views;
using static Posyra.Framelet.Proof.PickerChecks;

namespace Posyra.Framelet.Proof;

/// <summary>All text, clipboard data and focus changes here belong to the isolated headless desktop.</summary>
internal static class PickerInputChecks
{
    public static async Task RunAsync(IModTestContext host, Action<bool, string> check)
    {
        var editor = new TextBox { Text = "edit here" };
        var other = new TextBox();
        var owner = new Window { Content = new StackPanel { Children = { editor, other } }, Width = 460, Height = 280 };
        owner.Show();
        await SettleAsync(host, owner);
        try
        {
            var settings = new FrameletSettings { Motion = MotionChoice.Full };
            await using var shelf = new ClipboardShelf(owner.Clipboard!, settings, host.DataDirectory, () => 1, () => false);
            shelf.Configure();
            var original = Clip.Plain("fixture");
            shelf.History.Remember(original);
            var helper = new Helper();
            var picker = new ClipboardPicker(shelf, settings, ClipAction.Paste, inputHelper: helper);
            check(!picker.ShowActivated && helper.Overlay && helper.Calls.SequenceEqual(["policy", "prepare"]),
                "the picker prepares a non-activating overlay route before mapping its window");
            picker.Show();
            await SettleAsync(host, picker);
            check(picker.UsedDelegatedInput && helper.Calls.SequenceEqual(["policy", "prepare", "capture"]) &&
                Find<TextBox>(picker, "SearchHistory").IsKeyboardFocusWithin,
                "delegated search receives logical focus without foreground activation");
            helper.Input.IsComposing = true;
            KeyPress(picker, Key.Enter);
            KeyPress(picker, Key.Escape);
            check(!picker.Completion.IsCompleted && picker.IsVisible, "native preedit consumes submit and cancel before history shortcuts");
            helper.Input.IsComposing = false;
            picker.ShowMode(ClipAction.Pin);
            picker.ShowMode(ClipAction.Paste);
            check(helper.Calls.Count == 3 && helper.Input.IsActive, "mode changes keep the same live input lease");
            KeyPress(picker, Key.Enter);
            KeyPress(picker, Key.Enter);
            var chosen = await picker.Completion.WaitAsync(TimeSpan.FromSeconds(2));
            check(chosen is { Action: ClipAction.Paste } && chosen.Item == original && !picker.IsVisible &&
                !helper.Input.IsActive && helper.Input.Releases == 1 && helper.Input.ListenerCount == 0,
                "double Enter returns one choice only after disposing the delegated route exactly once");
            var interrupted = new Helper();
            var lost = new ClipboardPicker(shelf, settings, ClipAction.Paste, inputHelper: interrupted);
            lost.Show();
            await SettleAsync(host, lost);
            interrupted.Input.Lose();
            check(await lost.Completion.WaitAsync(TimeSpan.FromSeconds(2)) is null && interrupted.Input.ListenerCount == 0 &&
                !lost.ReturnToEditor && !interrupted.Calls.Contains("foreground"), "capture loss cancels the picker without stealing focus back");
            foreach (var prepare in new[] { false, true })
            {
                var fallback = new Helper { CanPrepare = prepare, CanCapture = false };
                var plain = new ClipboardPicker(shelf, settings, ClipAction.Paste, inputHelper: fallback);
                plain.Show();
                await SettleAsync(host, plain);
                check(!plain.UsedDelegatedInput && fallback.Calls.Contains("normal") && fallback.Calls.Contains("capture") == prepare &&
                    Find<TextBox>(plain, "SearchHistory").IsKeyboardFocusWithin,
                    $"unavailable {(prepare ? "capture" : "preparation")} restores ordinary search and keyboard navigation");
                plain.Close();
                check(await plain.Completion is null, "closing a fallback picker never requests paste");
            }

            await RapidSearchAsync(host, owner, check);

            owner.Activate();
            editor.Focus();
            editor.SelectionStart = 5;
            editor.SelectionEnd = 9;
            await SettleAsync(host, owner);
            using (var previous = PasteTarget.ForEditor(owner, editor)!)
            {
                var canceled = new ClipboardPicker(shelf, settings, ClipAction.Paste);
                canceled.Show(owner);
                await SettleAsync(host, canceled);
                KeyPress(canceled, Key.Escape);
                var result = await canceled.Completion.WaitAsync(TimeSpan.FromSeconds(2));
                if (canceled.ReturnToEditor) previous.ResumeEditor();
                check(result is null && canceled.ReturnToEditor && editor.IsKeyboardFocusWithin && editor.SelectionStart == 5 &&
                    editor.SelectionEnd == 9 && editor.Text == "edit here", "Escape returns focus and selection to the original owner without pasting");
            }
            using var target = PasteTarget.ForEditor(owner, editor)!;
            var write = await shelf.WriteAsync(original, default);
            check(await target.PasteAsync(() => shelf.IsCurrent(write), ct => shelf.MatchesAsync(write, ct), default, item: write.Item),
                "the original in-app editor admits a verified paste without platform input injection");
            await SettleAsync(host, owner);
            check(editor.Text == "edit fixture" && string.IsNullOrEmpty(other.Text), "in-app paste replaces precisely the selected range");
            other.Focus();
            check(!await target.PasteAsync(() => true, _ => Task.FromResult(true), default) && string.IsNullOrEmpty(other.Text),
                "moving to another field cannot redirect a pending in-app paste");
            editor.Focus();
            editor.SelectionStart = 5;
            editor.SelectionEnd = 12;
            using var emptyFocus = PasteTarget.ForEditor(owner, editor)!;
            owner.FocusManager!.Focus(null);
            var replacement = await shelf.WriteAsync(Clip.Plain("restored"), default);
            var restored = await emptyFocus.PasteAsync(() => shelf.IsCurrent(replacement), ct => shelf.MatchesAsync(replacement, ct),
                default, allowRestore: false, item: replacement.Item);
            await SettleAsync(host, owner);
            check(restored && editor.IsKeyboardFocusWithin && editor.Text == "edit restored",
                $"an active owner with empty focus regains precisely its original selection without OS activation ({restored}, active {owner.IsActive}, focus {editor.IsKeyboardFocusWithin}, {editor.Text?.Length}, {editor.SelectionStart}–{editor.SelectionEnd})");
            using var withdrawn = PasteTarget.ForEditor(owner, editor)!;
            check(!await withdrawn.PasteAsync(() => true, _ => { owner.FocusManager.Focus(null); return Task.FromResult(true); }, default) &&
                !editor.IsKeyboardFocusWithin && editor.Text == "edit restored", "clearing focus during verification never triggers a second refocus");
            editor.Focus();
            using var moved = PasteTarget.ForEditor(owner, editor)!;
            editor.SelectionStart = editor.SelectionEnd = 0;
            var stale = moved.PasteAsync(() => true, _ => Task.FromResult(true), default);
            check(!await stale && editor.Text == "edit restored", "a deliberate caret move cancels paste at the stale position");
            using var edited = PasteTarget.ForEditor(owner, editor)!;
            editor.Text = "a newer draft";
            check(!await edited.PasteAsync(() => true, _ => Task.FromResult(true), default) && editor.Text == "a newer draft",
                "an intervening edit invalidates the selection without inspecting its text");
            editor.Text = "deliberate input";
            editor.SelectionStart = 2;
            editor.SelectionEnd = 7;
            using var changedAfterBlur = PasteTarget.ForEditor(owner, editor)!;
            other.Focus();
            editor.Focus();
            editor.SelectionStart = editor.SelectionEnd = 11;
            var selected = await shelf.WriteAsync(Clip.Plain("REPLACED"), default);
            check(!await changedAfterBlur.PasteAsync(() => shelf.IsCurrent(selected), ct => shelf.MatchesAsync(selected, ct), default,
                item: selected.Item) && editor.SelectionStart == 11 && editor.SelectionEnd == 11 && editor.Text == "deliberate input",
                "refocusing and deliberately moving the caret never restores an older selection");
            using var limited = PasteTarget.ForEditor(owner, editor)!;
            try
            {
                editor.MaxLength = 16;
                await limited.PasteAsync(() => true, _ => Task.FromResult(true), default, item: selected.Item);
                check(false, "a full input box must not truncate a verified paste");
            }
            catch (UserNotice) { check(editor.Text == "deliberate input", "the text limit preserves the complete original input"); }
            finally { editor.MaxLength = 0; }
            using var consumed = PasteTarget.ForEditor(owner, editor)!;
            editor.PastingFromClipboard += (_, args) => args.Handled = true;
            check(!await consumed.PasteAsync(() => true, _ => Task.FromResult(true), default, item: selected.Item) &&
                editor.Text == "deliberate input", "an editor's paste veto is respected without another clipboard read");
            editor.PasswordChar = '*';
            check(PasteTarget.ForEditor(owner, editor) is null && PasteTarget.ForEditor(owner, new TextBox { IsReadOnly = true }) is null,
                "private and read-only editors are never direct paste destinations");
        }
        finally { owner.Close(); }

        await TimingAsync(check);
    }

    private static async Task RapidSearchAsync(IModTestContext host, Window owner, Action<bool, string> check)
    {
        var settings = new FrameletSettings { ClipboardCount = 250, ClipboardMinutes = 0 };
        await using var shelf = new ClipboardShelf(owner.Clipboard!, settings, host.DataDirectory, () => 1, () => false);
        shelf.Configure();
        for (var i = 249; i >= 0; i--) shelf.History.Remember(Clip.Plain($"coast {i:000} sample"));
        async Task<ClipboardPicker> Open()
        {
            var picker = new ClipboardPicker(shelf, settings, ClipAction.Paste);
            picker.Show();
            await SettleAsync(host, picker);
            return picker;
        }
        var typed = await Open();
        var query = Find<TextBox>(typed, "SearchHistory");
        var first = Find<Button>(typed, "HistoryRow.0");
        query.Text = "co";
        query.Text = "coast";
        await SettleAsync(host, typed);
        check(ReferenceEquals(first, Find<Button>(typed, "HistoryRow.0")),
            "filtering 250 entries keeps unchanged visible rows attached");
        query.Text = "coast 243";
        KeyPress(typed, Key.Enter);
        check((await typed.Completion.WaitAsync(TimeSpan.FromSeconds(2)))?.Item.Text == "coast 243 sample",
            "Enter in the same input turn uses the newest search even before TextChanged");
        var numbered = await Open();
        Find<TextBox>(numbered, "SearchHistory").Text = "coast 21";
        KeyPress(numbered, Key.D3, KeyModifiers.Control);
        check((await numbered.Completion.WaitAsync(TimeSpan.FromSeconds(2)))?.Item.Text == "coast 212 sample",
            "a fast number shortcut indexes the filtered results");
        var empty = await Open();
        Find<TextBox>(empty, "SearchHistory").Text = "no such value";
        KeyPress(empty, Key.Enter);
        await SettleAsync(host, empty);
        check(empty.IsVisible && !empty.Completion.IsCompleted, "a no-match query cannot immediately paste the old first row");
        if (empty.IsVisible) empty.Close();
        var paged = await Open();
        var scroll = Find<Panel>(paged, "HistoryResults").Children.OfType<ScrollViewer>().Single();
        var firstPage = Find<Button>(paged, "HistoryRow.0");
        scroll.ScrollToEnd();
        await SettleAsync(host, paged);
        check(Find<Button>(paged, "HistoryRow.18").IsEffectivelyVisible && ReferenceEquals(firstPage, Find<Button>(paged, "HistoryRow.0")),
            "scrolling near the end appends another page and keeps earlier rows alive");
        for (var i = 0; i < 11; i++) KeyPress(paged, Key.PageDown);
        KeyPress(paged, Key.Enter);
        check((await paged.Completion.WaitAsync(TimeSpan.FromSeconds(2)))?.Item.Text == "coast 066 sample",
            "repeated Page Down can cross multiple lazy batches and select the exact item");
        var narrowed = await Open();
        var search = Find<TextBox>(narrowed, "SearchHistory");
        search.Text = "coast 03";
        KeyPress(narrowed, Key.Down);
        search.Text = "coast 0";
        KeyPress(narrowed, Key.Down);
        await SettleAsync(host, narrowed);
        KeyPress(narrowed, Key.Enter);
        check((await narrowed.Completion.WaitAsync(TimeSpan.FromSeconds(2)))?.Item.Text == "coast 001 sample",
            "backspacing broadens the search and queued notifications respect subsequent navigation");
        var fresh = await Open();
        shelf.History.Remember(Clip.Plain("arrived while opening"));
        KeyPress(fresh, Key.Enter);
        check((await fresh.Completion.WaitAsync(TimeSpan.FromSeconds(2)))?.Item.Text == "arrived while opening",
            "the initial clipboard scan updates the default selection before navigation");
        var navigated = await Open();
        KeyPress(navigated, Key.Down);
        shelf.History.Remember(Clip.Plain("later arrival"));
        KeyPress(navigated, Key.Enter);
        check((await navigated.Completion.WaitAsync(TimeSpan.FromSeconds(2)))?.Item.Text == "coast 000 sample",
            "a late arrival cannot displace a deliberately selected row");
    }

    private static async Task TimingAsync(Action<bool, string> check)
    {
        var focus = new Destination { Ready = true };
        var immediate = focus.PasteAsync(() => true, _ => Task.FromResult(true), default, allowRestore: false);
        check(immediate.IsCompletedSuccessfully && await immediate && focus.Sends == 1 && focus.Restores == 0,
            "a ready delegated destination has no artificial wait or foreground request");
        focus.Ready = false;
        var verifications = 0;
        var pending = focus.PasteAsync(() => true, _ => { verifications++; return Task.FromResult(true); }, default);
        await Task.Delay(530);
        check(!pending.IsCompleted && focus.Sends == 1 && verifications == 0, "held modifiers beyond the old timeout do not send a shortcut early");
        focus.Ready = true;
        check(await pending && verifications == 1 && focus.Sends == 2, "releasing the modifiers triggers one verified gesture");
        focus.Ready = false;
        var current = true;
        var superseded = focus.PasteAsync(() => current, _ => Task.FromResult(true), default);
        current = false;
        check(!await superseded && focus.Sends == 2, "another selection invalidates an in-flight paste");
        using var stop = new CancellationTokenSource();
        var canceled = focus.PasteAsync(() => true, _ => Task.FromResult(true), stop.Token);
        stop.Cancel();
        try { await canceled; check(false, "paste should observe shutdown"); }
        catch (OperationCanceledException) { check(focus.Sends == 2, "unloading cancels a pending paste"); }
        focus.Ready = true;
        focus.Matches = false;
        var changed = focus.PasteAsync(() => true, _ => Task.FromResult(true), default);
        check(changed.IsCompletedSuccessfully && !await changed && focus.Sends == 2,
            "a different concrete field cancels immediately, without waiting to switch back");
        focus.Matches = null;
        var retry = focus.PasteAsync(() => true, _ => Task.FromResult(true), default);
        focus.Matches = true;
        check(await retry && focus.Sends == 3, "a temporarily unknown field can settle before the deadline");
        var attempts = 0;
        focus.FocusChecks = new Queue<bool?>([true, null, true, true]);
        check(await focus.PasteAsync(() => true, _ => { attempts++; return Task.FromResult(true); }, default) &&
            focus.Sends == 4 && attempts == 2, "an inconclusive last check revalidates content and sends once");
        focus.FocusChecks = new Queue<bool?>([true, false, true]);
        check(!await focus.PasteAsync(() => true, _ => Task.FromResult(true), default) && focus.Sends == 4,
            "a definite last-moment destination change cancels without retry");
        var stalled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var late = focus.PasteAsync(() => true, _ => stalled.Task, default);
        check(!await late.WaitAsync(TimeSpan.FromSeconds(5)) && focus.Sends == 4,
            "an unresponsive clipboard read expires without injecting into a later selection");
        stalled.SetResult(true);
        await Task.Yield();
        check(focus.Sends == 4, "completion after the verification deadline cannot inject a late paste");
        focus.Accept = false;
        check(!await focus.PasteAsync(() => true, _ => Task.FromResult(true), default) && focus.Sends == 5,
            "an ambiguous native result never causes a second paste gesture");
    }

    private sealed class Destination : PasteTarget
    {
        public bool Ready, Accept = true;
        public bool? Matches = true;
        public Queue<bool?> FocusChecks = new();
        protected override ValueTask<bool?> MatchesFocusAsync(CancellationToken token) =>
            ValueTask.FromResult(FocusChecks.TryDequeue(out var value) ? value : Matches);
        public int Sends, Restores;
        protected override bool TryRestore() { Restores++; return true; }
        protected override bool IsReady() => Ready;
        protected override bool SendPaste() { Sends++; return Accept; }
    }

    private sealed class Lease : IWindowInputCapture
    {
        public bool IsActive { get; private set; } = true;
        public bool IsComposing { get; set; }
        public int Releases { get; private set; }
        public int ListenerCount => Lost?.GetInvocationList().Length ?? 0;
        public event EventHandler? Lost;
        public void Dispose() { IsActive = false; Releases++; }
        public void Lose() { IsActive = false; Lost?.Invoke(this, EventArgs.Empty); }
    }

    private sealed class Helper : IWindowHelper
    {
        public Lease Input { get; } = new();
        public List<string> Calls { get; } = [];
        public bool CanPrepare = true, CanCapture = true;
        public bool Overlay;
        public void SetWindowProperties(Window window, WindowInputMode? inputMode = null, bool? hitTestVisible = null, WindowLayer? layer = null)
        {
            Overlay = layer == WindowLayer.Overlay;
            Calls.Add(inputMode == WindowInputMode.NonActivatingTextInput ? "policy" : "normal");
        }
        public bool TryPrepareInput(Window window) { Calls.Add("prepare"); return CanPrepare && !window.IsVisible; }
        public IWindowInputCapture? TryCaptureInput(Window window)
        {
            Calls.Add("capture");
            return CanCapture && window.IsVisible && Find<TextBox>(window, "SearchHistory").IsAttachedToVisualTree() ? Input : null;
        }
        public bool BringToForeground(Window window) { Calls.Add("foreground"); window.Activate(); return true; }
        public void SetCloaked(Window window, bool cloaked) => throw new NotSupportedException();
        public bool GetEffectiveVisible(Window window) => window.IsVisible;
        public void RaiseWindow(Window window) => throw new NotSupportedException();
        public bool? IsRegionCovered(Window window, PixelRect bounds) => null;
        public bool AnyModelDialogOpened(Window window) => false;
        public void RequestUserAttention(Window window) => throw new NotSupportedException();
        public double SetCornerRadius(Window window, double radius) => radius;
        public void InitializeWindow(Window window) { }
        public bool TryGetRestoredBounds(Window window, out PixelPoint position, out Size clientSize, out WindowState nativeWindowState) =>
            throw new NotSupportedException();
        public bool TrySetRestoredBounds(Window window, PixelPoint normalPosition, Size normalClientSize) => false;
    }
}
