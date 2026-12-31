using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Everywhere.AI;
using Everywhere.Chat;
using Everywhere.Modding.Testing;
using Microsoft.Extensions.DependencyInjection;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using Posyra.Framelet.Views;
using static Posyra.Framelet.Proof.PickerChecks;

namespace Posyra.Framelet.Proof;

internal static class QuickAskChecks
{
    public static bool IsOpen(Window editor) => editor.GetVisualDescendants().OfType<Border>().Any(menu =>
        AutomationProperties.GetAutomationId(menu) == "Framelet.AskMenu" && menu.IsEffectivelyVisible && menu.IsHitTestVisible);

    public static async Task RunAsync(IModTestContext host, AssistantLabel assistant, string output, Action<bool, string> check)
    {
        var settings = new FrameletSettings
        {
            Motion = MotionChoice.Off, Dock = ToolbarDock.Bottom, DefaultRecipe = Recipe.Ocr, Chat = ChatTarget.New,
            Language = "日本語", Instruction = "{width} × {height} · {language}", CustomQuestion = "Review this detail"
        };
        var current = assistant;
        var chats = host.Services.GetRequiredService<IChatContextManager>();
        var snapshots = 0;
        var deliveries = new List<EditorResult>();
        var hold = false;
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var editor = new EditorWindow(PixelChecks.Pattern(505, 465), settings, () => current, (_, result, _) =>
        {
            deliveries.Add(result);
            return hold ? gate.Task : Task.FromResult(false);
        }, new PixelRect(0, 0, 505, 465), isNewCapture: true,
            captureNavigation: () => { snapshots++; return chats.CaptureNavigationSnapshot(); });
        editor.Show();
        try
        {
            await SettleAsync(host, editor);
            var canvas = Find<PixelCanvas>(editor, "Canvas");
            canvas.Select(new Box(32, 56, 410, 246));
            canvas.SetText(new(80, 120), -1, "Marked");
            var scene = canvas.Scene;
            await SettleAsync(host, editor);
            var ask = Find<Button>(editor, "Ask");
            var outside = new Point(3, 3);
            var trigger = ask.TranslatePoint(new Rect(ask.Bounds.Size).Center, editor)!.Value;
            editor.MouseMove(trigger);
            await AppearanceChecks.UntilAsync(host, () => IsOpen(editor));
            editor.MouseMove(outside);
            await AppearanceChecks.UntilAsync(host, () => !IsOpen(editor));
            check(deliveries.Count == 0 && canvas.Scene == scene, "leaving Ask dismisses the hover menu without touching the image");
            editor.MouseMove(trigger);
            await AppearanceChecks.UntilAsync(host, () => IsOpen(editor));
            KeyPress(editor, Key.Space);
            KeyPress(editor, Key.Space);
            check(!IsOpen(editor) && canvas.IsPanning && snapshots == 0, "repeating Space after a hover only pans the canvas");
            editor.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            editor.MouseMove(outside);
            editor.MouseMove(trigger);
            await AppearanceChecks.UntilAsync(host, () => IsOpen(editor));
            Click(editor, ask);
            editor.MouseMove(outside);
            await Task.Delay(300);
            KeyPress(editor, Key.Enter);
            KeyPress(editor, Key.Enter);
            check(IsOpen(editor) && snapshots == 0 && deliveries.Count == 0,
                "a click after hovering keeps Ask open and repeated Enter cannot choose an unselected preset");
            KeyPress(editor, Key.Escape);

            // Dispatch Click without a preceding pointer enter, as with an accessibility invocation.
            void Open()
            {
                ask.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                editor.UpdateLayout();
            }
            Open();
            var menu = Find<Border>(editor, "AskMenu");
            var recipes = Enum.GetValues<Recipe>();
            check(IsOpen(editor) && recipes.All(recipe =>
            {
                var item = Find<Button>(menu, "QuickAsk." + recipe);
                var origin = item.TranslatePoint(default, editor);
                return item.IsEffectivelyVisible && origin is { X: >= 0, Y: >= 0 } &&
                    origin.Value.X + item.Bounds.Width <= editor.ClientSize.Width && origin.Value.Y + item.Bounds.Height <= editor.ClientSize.Height;
            }), "click alone opens seven reachable choices above the narrow bottom toolbar");
            KeyPress(editor, Key.Escape);
            check(!IsOpen(editor) && editor.IsVisible && canvas.Scene == scene && deliveries.Count == 0,
                "Escape dismisses only the Ask menu");
            Click(editor, ask);
            editor.MouseMove(outside);
            editor.MouseDown(outside, MouseButton.Left);
            editor.MouseUp(outside, MouseButton.Left);
            check(!IsOpen(editor) && editor.IsVisible && canvas.Scene == scene && deliveries.Count == 0,
                "clicking outside Ask leaves the crop and marks intact");

            Open();
            editor.KeyPress(Key.LeftShift, RawInputModifiers.Shift, PhysicalKey.ShiftLeft, null);
            editor.KeyPress(Key.Tab, RawInputModifiers.Shift, PhysicalKey.Tab, null);
            editor.KeyRelease(Key.Tab, RawInputModifiers.Shift, PhysicalKey.Tab, null);
            editor.KeyRelease(Key.LeftShift, RawInputModifiers.None, PhysicalKey.ShiftLeft, null);
            check(IsOpen(editor) && Find<Button>(editor, "QuickAsk.Custom").IsFocused, "Shift+Tab reaches Custom from the Ask trigger");
            KeyPress(editor, Key.End);
            KeyPress(editor, Key.Down);
            KeyPress(editor, Key.Up);
            editor.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            editor.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            await editor.Pending;
            await SettleAsync(host, editor);
            var input = Find<TextBox>(editor, "Question");
            check(!IsOpen(editor) && input.IsFocused && input.Text == settings.CustomQuestion && deliveries.Count == 0 && snapshots == 1 &&
                Find<Button>(editor, "Recipe.Custom").Tag is Tone.Accent && canvas.Scene == scene,
                "keyboard wrap selects Custom regardless of the default recipe and never copies or nudges the selection");
            input.Text = "Unsent personal question";
            KeyPress(editor, Key.Tab);
            KeyPress(editor, Key.Tab);
            input.Text = "Unsent edits to OCR";
            KeyPress(editor, Key.Escape);
            KeyPress(editor, Key.Enter);
            await editor.Pending;
            var copy = deliveries.Single().Image ?? throw new InvalidOperationException("Missing reference PNG.");
            deliveries.Clear();

            async Task ChooseAsync(Recipe recipe)
            {
                Open();
                Click(editor, Find<Button>(editor, "QuickAsk." + recipe));
                await editor.Pending;
            }
            foreach (var recipe in recipes.Where(recipe => recipe != Recipe.Custom))
            {
                var before = snapshots;
                await ChooseAsync(recipe);
                var text = Prompts.Compose(recipe, settings, copy.Width, copy.Height) + $"\n\n{copy.Width} × {copy.Height} · 日本語";
                check(deliveries is [{ Action: EditorAction.Ask, Image: { } image, Question: { IsDraft: false } question }] &&
                    image.Id == copy.Id && question.Text == text && question.Target == settings.Chat && question.AssistantId == assistant.Id &&
                    snapshots == before + 1 && question.Origin?.Navigation == chats.CaptureNavigationSnapshot() &&
                    !IsOpen(editor) && !editor.GetVisualDescendants().OfType<QuestionPanel>().Any() && editor.Topmost,
                    $"{recipe} directly submits the annotated PNG, localized preset and expanded instructions exactly once");
                deliveries.Clear();
            }
            await ChooseAsync(Recipe.Custom);
            await SettleAsync(host, editor);
            check(Find<TextBox>(editor, "Question").Text == "Unsent personal question" && deliveries.Count == 0,
                "Custom restores its own unsent text after other recipes without sharing it with quick actions");
            KeyPress(editor, Key.Escape);

            var textOnly = new CustomAssistant { Configuration = new AdvancedAssistantConfiguration { InputModalities = Modalities.Text } };
            var incomplete = new CustomAssistant { Configuration = new AdvancedAssistantConfiguration { InputModalities = Modalities.Image } };
            var draftCases = new[]
            {
                (assistant, false), (new AssistantLabel(null, "None"), true),
                (new AssistantLabel(textOnly.Id, "Text", new(textOnly, null, null)), true),
                (new AssistantLabel(incomplete.Id, "No model", new(incomplete, null, null)), true)
            };
            foreach (var (label, canSend) in draftCases)
            {
                current = label;
                settings.CanSend = canSend;
                await ChooseAsync(Recipe.Translate);
                check(deliveries is [{ Question: { IsDraft: true }, Image: { } image }] && image.Id == copy.Id && !IsOpen(editor),
                    $"quick translation only creates a draft with {label.Name} when sending is disabled or vision is unavailable");
                deliveries.Clear();
            }

            settings.CanSend = true;
            var conversation = new AssistantLabel(Guid.NewGuid(), "Conversation fixture");
            current = assistant with { CurrentChat = conversation };
            settings.Chat = ChatTarget.Current;
            var origin = chats.CaptureNavigationSnapshot();
            Open();
            check(Find<Border>(editor, "AskMenu").GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == conversation.Name),
                "the quick menu shows the current conversation assistant instead of the global default");
            chats.CreateChat(true);
            Click(editor, Find<Button>(editor, "QuickAsk.Explain"));
            await editor.Pending;
            check(deliveries is [{ Question: { Target: ChatTarget.Current } bound }] && bound.AssistantId == conversation.Id &&
                bound.Origin?.Navigation == origin && bound.Origin?.IsCurrent(chats) == false,
                "choosing a preset after navigation cannot rebind the displayed assistant to a different conversation");
            deliveries.Clear();
            await ChooseAsync(Recipe.Custom);
            await SettleAsync(host, editor);
            var switchTarget = Find<Button>(editor, "Target");
            var name = Find<TextBlock>(editor, "AssistantName");
            // This custom editor remembers its previous destination (New) independently of quick presets.
            check(name.Text == assistant.Name, "reopening Custom keeps the saved new-chat target and its default assistant");
            Click(editor, switchTarget);
            check(name.Text == conversation.Name, "switching the editor destination to Current updates the assistant label");
            Click(editor, switchTarget);
            check(name.Text == assistant.Name, "switching to Temporary restores the global assistant before review");
            KeyPress(editor, Key.Escape);
            settings.Chat = ChatTarget.New;
            current = assistant;
            hold = true;
            Open();
            KeyPress(editor, Key.Down);
            KeyPress(editor, Key.Enter);
            await AppearanceChecks.UntilAsync(host, () => deliveries.Count > 0);
            editor.Shortcut(EditorWindow.CommandKey.Ask);
            KeyPress(editor, Key.Enter);
            check(deliveries is [{ Question: { IsDraft: false } first }] &&
                first.Text.StartsWith(Prompts.Compose(Recipe.Explain, settings, copy.Width, copy.Height), StringComparison.Ordinal) &&
                !IsOpen(editor) && !editor.Pending.IsCompleted, "Down and Enter select the first preset once while the host handoff is pending");
        }
        finally
        {
            gate.TrySetResult(false);
            await editor.Pending;
            if (editor.IsVisible) editor.Close();
        }
        await CheckLayoutAsync(host, assistant, output, check);
    }

    private static async Task CheckLayoutAsync(IModTestContext host, AssistantLabel assistant, string output, Action<bool, string> check)
    {
        var settings = new FrameletSettings { Motion = MotionChoice.Off, Dock = ToolbarDock.Top, CanSend = false };
        var editor = new EditorWindow(PixelChecks.Pattern(720, 480), settings, () => assistant,
            (_, _, _) => throw new InvalidOperationException("Browsing should not send an image.")) { Width = 460, Height = 320 };
        editor.Show();
        try
        {
            await SettleAsync(host, editor);
            var ask = Find<Button>(editor, "Ask");
            Click(editor, ask);
            await SettleAsync(host, editor);
            var menu = Find<Border>(editor, "AskMenu");
            check(menu.TranslatePoint(default, editor)?.Y >= ask.TranslatePoint(new Point(0, ask.Bounds.Height), editor)?.Y &&
                menu.TranslatePoint(new Point(0, menu.Bounds.Height), editor)?.Y <= editor.ClientSize.Height &&
                menu.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == Tr.Of("仅草稿", "Draft only")),
                "the top toolbar opens down with the draft-only action visible in the smallest editor");
            var scroll = menu.GetVisualDescendants().OfType<ScrollViewer>().Single();
            KeyPress(editor, Key.End);
            KeyPress(editor, Key.Up);
            await SettleAsync(host, editor);
            var summary = Find<Button>(editor, "QuickAsk.Summarize");
            var end = summary.TranslatePoint(new Point(0, summary.Bounds.Height), scroll);
            check(summary.IsFocused && end?.Y <= scroll.Viewport.Height + 1 && end?.Y >= summary.Bounds.Height - 1,
                "keyboard navigation scrolls a whole action into view even in the smallest editor");
            KeyPress(editor, Key.Home);
            await SettleAsync(host, editor);
            check(Find<Button>(editor, "QuickAsk.Explain").IsFocused && scroll.Offset.Y == 0,
                "Home scrolls back to the first quick question");
            KeyPress(editor, Key.Escape);
            var grip = Find<Border>(editor, "ToolGrip");
            var start = grip.TranslatePoint(new Point(9, 12), editor)!.Value;
            var offset = 160 - ask.TranslatePoint(new Rect(ask.Bounds.Size).Center, editor)!.Value.Y;
            CanvasChecks.Drag(editor, start, start + new Point(0, offset));
            await SettleAsync(host, editor);
            Click(editor, ask);
            await SettleAsync(host, editor);
            menu = Find<Border>(editor, "AskMenu");
            var area = menu.TranslatePoint(default, editor)!.Value;
            check(area.X >= 0 && area.Y >= 0 && area.X + menu.Bounds.Width <= ask.TranslatePoint(default, editor)?.X + 1 &&
                area.Y + menu.Bounds.Height <= editor.ClientSize.Height && menu.GetVisualDescendants().OfType<ScrollViewer>().Single().Viewport.Height >= 180,
                "a toolbar dragged to mid-screen uses the wider side to show all seven actions");
            Renders.Save(Find<Panel>(editor, "Editor"), output, "ask-menu-compact");
        }
        finally { editor.Close(); }
    }
}
