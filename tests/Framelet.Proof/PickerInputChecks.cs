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
            await using var shelf = new ClipboardShelf(owner.Clipboard!, settings, () => 1, () => false);
            shelf.Configure();
            var original = Clip.Plain("fixture");
            shelf.History.Remember(original);
            var helper = new Helper();
            var picker = new ClipboardPicker(shelf, settings, ClipAction.Paste, inputHelper: helper);
            check(!picker.ShowActivated && helper.Calls.SequenceEqual(["policy", "prepare"]),
                "the picker prepares a non-activating input route before mapping its window");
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
                !interrupted.Calls.Contains("foreground"), "capture loss cancels the picker without stealing focus back");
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

            owner.Activate();
            editor.Focus();
            editor.SelectionStart = 5;
            editor.SelectionEnd = 9;
            await SettleAsync(host, owner);
            using var target = PasteTarget.ForEditor(owner, editor)!;
            var write = await shelf.WriteAsync(original, default);
            check(await target.PasteAsync(() => shelf.IsCurrent(write), ct => shelf.MatchesAsync(write, ct), default),
                "the original in-app editor admits a verified paste without platform input injection");
            await SettleAsync(host, owner);
            check(editor.Text == "edit fixture" && string.IsNullOrEmpty(other.Text), "in-app paste replaces precisely the selected range");
            other.Focus();
            check(!await target.PasteAsync(() => true, _ => Task.FromResult(true), default) && string.IsNullOrEmpty(other.Text),
                "moving to another field cannot redirect a pending in-app paste");
            editor.PasswordChar = '*';
            check(PasteTarget.ForEditor(owner, editor) is null && PasteTarget.ForEditor(owner, new TextBox { IsReadOnly = true }) is null,
                "private and read-only editors are never direct paste destinations");
        }
        finally { owner.Close(); }

        await TimingAsync(check);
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
        focus.Accept = false;
        check(!await focus.PasteAsync(() => true, _ => Task.FromResult(true), default) && focus.Sends == 4,
            "an ambiguous native result never causes a second paste gesture");
    }

    private sealed class Destination : PasteTarget
    {
        public bool Ready, Accept = true;
        public bool? Matches = true;
        protected override ValueTask<bool?> MatchesFocusAsync(CancellationToken token) => ValueTask.FromResult(Matches);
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
        public void SetWindowProperties(Window window, WindowInputMode? inputMode = null, bool? hitTestVisible = null, WindowLayer? layer = null) =>
            Calls.Add(inputMode == WindowInputMode.NonActivatingTextInput ? "policy" : "normal");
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
