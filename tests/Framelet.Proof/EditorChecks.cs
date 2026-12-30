using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.VisualTree;
using Everywhere.I18N;
using Everywhere.Interop;
using Microsoft.Extensions.DependencyInjection;
using Posyra.Framelet.Ui;
using Everywhere.Modding.Testing;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Views;
using SkiaSharp;
using static Posyra.Framelet.Proof.PickerChecks;
using static Posyra.Framelet.Proof.CanvasChecks;
using static Posyra.Framelet.Core.Tr;

namespace Posyra.Framelet.Proof;

internal static class EditorChecks
{
    public static async Task RunAsync(IModTestContext host, string output, Action<bool, string> check)
    {
        var previous = LocaleManager.CurrentLocale;
        var source = await File.ReadAllBytesAsync("tests/fixtures/coast.png");
        var studio = new AssistantLabel(Guid.NewGuid(), "Studio Vision");
        var alt = new AssistantLabel(Guid.NewGuid(), "Mochi Vision");
        var assistant = studio with { Choices = () => [studio, alt] };
        try
        {
            foreach (var chinese in new[] { false, true })
            {
                LocaleManager.CurrentLocale = chinese ? LocaleName.ZhHans : LocaleName.En;
                var settings = new FrameletSettings { Theme = chinese ? ThemeChoice.Dark : ThemeChoice.Light, Motion = MotionChoice.Full, TextSize = 31, StrokeWidth = 6, PenColor = "#FF603E" };
                var suffix = chinese ? ".zh-Hans" : "";
                EditorResult? received = null;
                var deliveries = 0;
                var editor = new EditorWindow(Pixels.Decode(source), settings, () => assistant, (_, result, _) =>
                {
                    deliveries++;
                    received = result;
                    return Task.FromResult(false);
                }, new PixelRect(0, 0, 1254, 706), isNewCapture: true);
                var layers = new List<bool>();
                editor.TextInputModeChanged += layers.Add;
                var initial = ((Panel)editor.Content!).Children;
                check(initial.OfType<PixelCanvas>().Single().Opacity == 1 &&
                    initial.OfType<Canvas>().Single().Children.First() is Control { Opacity: > 0 and < 1, RenderTransform.Value.IsIdentity: false },
                    "frozen pixels are opaque and the toolbar is primed before native Show");
                editor.Show();
                try
                {
                    await SettleAsync(host, editor);
                    var surface = Find<Panel>(editor, "Editor");
                    var canvas = Find<PixelCanvas>(editor, "Canvas");
                    editor.MouseMove(new Point(340, 333));
                    await SettleAsync(host, editor);
                    await Task.Delay(210);
                    Renders.Save(surface, output, "select" + suffix);
                    Drag(editor, new(128, 104), new(1004, 558));
                    await SettleAsync(host, editor);
                    check(editor.Selection.Width is >= 1166 and <= 1170 && canvas.Document.Current.Marks.Length == 0,
                        $"headless editor maps desktop selection to backing resolution ({editor.Selection.Width} px)");
                    var tools = Find<Border>(editor, "Tools");
                    var toolbar = tools.TranslatePoint(default, surface);
                    check(tools.IsVisible && toolbar?.Y >= 520 && toolbar?.X + tools.Bounds.Width <= 1254,
                        $"editor actions fit below the selection ({toolbar?.X:0}, {toolbar?.Y:0}, {tools.Bounds.Width:0} × {tools.Bounds.Height:0})");
                    KeyPress(editor, Key.F5);
                    await SettleAsync(host, editor);
                    check(canvas.HasGrid && !settings.HasThirds && !canvas.Document.Current.Marks.Any(),
                        "F5 toggles non-exported guides for the current image only");
                    KeyPress(editor, Key.F5);
                    Click(editor, Find<Button>(editor, "Tool.Rectangle"));
                    Drag(editor, new(218, 184), new(627, 532));
                    KeyPress(editor, Key.N);
                    Drag(editor, new(218, 184), new(218, 184));
                    KeyPress(editor, Key.T);
                    editor.MouseMove(new Point(684, 180));
                    editor.MouseDown(new Point(684, 180), MouseButton.Left);
                    editor.MouseUp(new Point(684, 180), MouseButton.Left);
                    await SettleAsync(host, editor);
                    var annotation = Find<TextBox>(editor, "TextEntry");
                    var markedText = annotation.GetVisualDescendants().OfType<TextPresenter>().First();
                    markedText.PreeditText = "baoliu";
                    KeyPress(editor, Key.Enter);
                    KeyPress(editor, Key.Escape);
                    check(!editor.Topmost && annotation.IsFocused && layers is [true], "annotation candidates own Enter and Escape at the ordinary window level");
                    markedText.PreeditText = null;
                    annotation.Text = Of("保留这辆电车", "Keep the tram");
                    KeyPress(editor, Key.Enter);
                    KeyPress(editor, Key.A);
                    Drag(editor, new(705, 223), new(627, 283));
                    editor.MouseMove(new Point(920, 472));
                    await SettleAsync(host, editor);
                    check(canvas.Scene.Marks is [{ Tool: Tool.Rectangle }, { Tool: Tool.Step }, { Tool: Tool.Text }, { Tool: Tool.Arrow }],
                        "mouse toolbar and keyboard tools commit four visible annotations");
                    KeyPress(editor, Key.V);
                    Drag(editor, new(666, 253), new(666, 253));
                    await SettleAsync(host, editor);
                    var originalArrow = canvas.Scene.Marks[^1];
                    check(canvas.Selected == 3 && Find<Button>(editor, "ReverseArrow").IsEffectivelyVisible &&
                        Find<Button>(editor, "DeleteMark").IsEffectivelyVisible, "the pointer exposes arrow direction, duplicate and delete controls");
                    Click(editor, Find<Button>(editor, "ReverseArrow"));
                    check(canvas.Scene.Marks[^1].B == originalArrow.A, "toolbar reverse changes the selected tip");
                    KeyPress(editor, Key.X);
                    Click(editor, Find<Button>(editor, "DuplicateMark"));
                    Click(editor, Find<Button>(editor, "DeleteMark"));
                    check(canvas.Scene.Marks.Length == 4 && canvas.Scene.Marks[^1] == originalArrow,
                        "toolbar delete removes only the duplicate and keeps the original direction");
                    Drag(editor, new(666, 253), new(666, 253));
                    await SettleAsync(host, editor);
                    await Task.Delay(205);
                    Renders.Save(surface, output, "editor" + suffix);
                    KeyPress(editor, Key.Escape);
                    check(canvas.Selected == -1 && editor.IsVisible, "Escape clears the annotation selection before closing the editor");
                    await SettleAsync(host, editor);
                    var ask = Find<Button>(editor, "Ask");
                    editor.MouseMove(ask.TranslatePoint(new Rect(ask.Bounds.Size).Center, editor)!.Value);
                    await AppearanceChecks.UntilAsync(host, () => QuickAskChecks.IsOpen(editor));
                    var menu = Find<Border>(editor, "AskMenu");
                    await AppearanceChecks.UntilAsync(host, () => menu.Opacity == 1 && menu.Bounds.Width > 0);
                    var translate = Find<Button>(menu, "QuickAsk.Translate");
                    editor.MouseMove(translate.TranslatePoint(new Rect(translate.Bounds.Size).Center, editor)!.Value);
                    await Task.Delay(290);
                    await SettleAsync(host, editor);
                    check(translate.IsPointerOver && QuickAskChecks.IsOpen(editor) && editor.Topmost && layers is [true, false] &&
                        deliveries == 0 && !editor.GetVisualDescendants().OfType<QuestionPanel>().Any(),
                        "hovering Ask and moving onto a preset keeps the menu open without entering input mode or sending");
                    Renders.Save(surface, output, "ask-menu" + suffix);
                    Click(editor, Find<Button>(menu, "QuickAsk.Custom"));
                    await editor.Pending;
                    await SettleAsync(host, editor);
                    var prompt = Find<TextBox>(editor, "Question");
                    check(!editor.Topmost && layers is [true, false, true] && prompt.IsFocused,
                        "the overlay yields its level before the question input gains focus");
                    await VerifyCompositionAsync(host, editor, prompt, check);
                    Press(prompt, Key.Tab);
                    Press(prompt, Key.Tab, KeyModifiers.Shift);
                    check(Kit.IsComposing(prompt) && prompt.IsFocused && Find<Button>(editor, "Recipe.Custom").Tag is Tone.Accent,
                        "Tab does not switch a recipe or move focus while Chinese input is composing");
                    KeyPress(editor, Key.Enter);
                    KeyPress(editor, Key.Enter, KeyModifiers.Meta);
                    KeyPress(editor, Key.Escape);
                    check(prompt.IsFocused && !editor.Topmost && received is null,
                        "unconfirmed Chinese input cannot close the panel, submit or create a draft");
                    CompositionClient(prompt).SetPreeditText(null);
                    check(received is null && string.IsNullOrEmpty(prompt.Text) &&
                        Find<Button>(editor, "Recipe.Custom").Tag is Tone.Accent && !Find<Button>(editor, "Send").IsEnabled,
                        "Custom opens an empty, focused question with no accidental send");
                    Return(prompt);
                    check(deliveries == 0 && string.IsNullOrEmpty(prompt.Text), "plain Enter ignores an empty question without inserting a blank line");
                    var policy = Find<TextBlock>(editor, "QuestionPolicy");
                    var promptTarget = Find<Button>(editor, "Target");
                    Click(editor, promptTarget);
                    Click(editor, promptTarget);
                    check(policy.Text?.Contains(Of("当前对话的上下文", "current chat context")) == true,
                        "the assistant destination warns before sending current chat history");
                    Click(editor, promptTarget);
                    prompt.Focus();
                    await Task.Delay(242);
                    Renders.Save(surface, output, "ask-empty" + suffix);
                    Click(editor, Find<Button>(editor, "ChooseAssistant"));
                    await SettleAsync(host, editor);
                    var filter = Find<TextBox>(editor, "AssistantSearch");
                    check(filter.IsFocused, "the assistant picker focuses search instead of the underlying question");
                    await Task.Delay(210);
                    Renders.Save(surface, output, "assistants" + suffix);
                    KeyPress(editor, Key.Tab);
                    check(Find<Button>(editor, "Recipe.Custom").Tag is Tone.Accent, "Tab in assistant search leaves recipes alone");
                    filter.Text = "MOCHI";
                    await SettleAsync(host, editor);
                    await Task.Delay(170);
                    Renders.Save(surface, output, "assistant" + suffix);
                    Return(filter);
                    await SettleAsync(host, editor);
                    check(prompt.IsFocused && Find<TextBlock>(editor, "AssistantName").Text == alt.Name && received is null,
                        "choosing another assistant returns focus without submitting anything");
                    var order = new[] { Recipe.Custom, Recipe.Explain, Recipe.Ocr, Recipe.Translate, Recipe.Table, Recipe.Solve, Recipe.Summarize };
                    foreach (var step in new[] { 1, -1 })
                    {
                        var correct = true;
                        for (var i = 1; i <= order.Length; i++)
                        {
                            var recipe = order[(order.Length + step * i) % order.Length];
                            var expected = Prompts.Compose(recipe, settings, 0, 0);
                            correct &= Press(prompt, Key.Tab, step > 0 ? KeyModifiers.None : KeyModifiers.Shift) &&
                                prompt.IsFocused && prompt.Text == expected && prompt.SelectedText == expected &&
                                Find<Button>(editor, "Recipe." + recipe).Tag is Tone.Accent;
                        }
                        check(correct && received is null, $"Tab cycle {step} wraps all seven visible recipes with focus and immediate selection");
                    }
                    Press(prompt, Key.F6);
                    check(Find<Button>(editor, "Draft").IsFocused, "F6 can leave the recipe cycle for the action row");
                    KeyPress(editor, Key.F6);
                    check(Find<Button>(editor, "ChooseAssistant").IsFocused, "F6 reaches the assistant control without a pointer");
                    KeyPress(editor, Key.F6);
                    check(prompt.IsFocused, "F6 returns to the active prompt");
                    Click(editor, Find<Button>(editor, "Recipe.Translate"));
                    check(prompt.Text?.Contains(Of("简体中文", "English")) == true, "translation recipe sets the target language");
                    Click(editor, Find<Button>(editor, "Recipe.Custom"));
                    prompt.Text = Of("我要把这张照片裁成竖版海报。如何保留标注的电车和远处的海岸线？", "How could I crop this into a vertical poster while keeping the marked tram and the coastline in view?");
                    prompt.CaretIndex = prompt.Text.Length;
                    prompt.SelectionStart = prompt.SelectionEnd = prompt.CaretIndex;
                    await SettleAsync(host, editor);
                    var written = prompt.Text;
                    editor.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                    editor.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                    await SettleAsync(host, editor);
                    check(prompt.IsFocused && prompt.SelectedText?.Length > 0 && prompt.SelectedText == prompt.Text,
                        "a platform-routed Tab keeps the entire next preset selected through layout");
                    Renders.Save(surface, output, "ask-tab" + suffix);
                    editor.KeyTextInput("新问题");
                    Press(prompt, Key.Tab);
                    Press(prompt, Key.Tab, KeyModifiers.Shift);
                    check(prompt.Text == "新问题" && prompt.SelectedText == "新问题" && deliveries == 0,
                        "typing immediately replaces the preset and switching back restores its own edits");
                    Click(editor, Find<Button>(editor, "Recipe.Custom"));
                    check(prompt.Text == written && prompt.Text?.Length > 10, "each prompt recipe remembers edits within this crop");
                    prompt.CaretIndex = prompt.Text?.Length ?? 0;
                    prompt.SelectionStart = prompt.SelectionEnd = prompt.CaretIndex;
                    await Task.Delay(285);
                    await SettleAsync(host, editor);
                    var preview = Find<Image>(editor, "QuestionPreview");
                    check(preview.IsEffectivelyVisible && preview.Bounds.Width >= 360 && preview.Source is Avalonia.Media.Imaging.Bitmap { PixelSize.Width: > 900 },
                        $"wide prompt has a sharp, substantial crop preview ({preview.Bounds.Size})");
                    Renders.Save(surface, output, "ask" + suffix);
                    if (chinese) Renders.Save(surface, output, "ask-high", 1.5);
                    Click(editor, Find<Button>(editor, "Inspect"));
                    await SettleAsync(host, editor);
                    Click(editor, Find<Button>(editor, "ZoomProof"));
                    KeyPress(editor, Key.Tab);
                    KeyPress(editor, Key.Enter, KeyModifiers.Control);
                    check(Find<Button>(editor, "Recipe.Custom").Tag is Tone.Accent && Find<Border>(editor, "ImageDetail").IsEffectivelyVisible && received is null, "reviewing larger image pixels never submits a prompt");
                    KeyPress(editor, Key.Escape);
                    await SettleAsync(host, editor);
                    check(prompt.IsFocused && prompt.Text == written, "Escape from enlarged review returns to the exact question");
                    prompt.CaretIndex = written!.Length;
                    prompt.SelectionStart = prompt.SelectionEnd = prompt.CaretIndex;
                    Return(prompt, KeyModifiers.Shift);
                    check(deliveries == 0 && prompt.Text?.Replace("\r", "") == written + "\n", "Shift+Enter inserts a line break in the real multiline question");
                    prompt.Text = written;
                    var composing = CompositionClient(prompt);
                    composing.SetPreeditText("tu", 2);
                    KeyPress(editor, Key.Enter);
                    check(deliveries == 0 && Kit.IsComposing(prompt), "Enter while choosing Chinese characters cannot send even with an existing question");
                    composing.SetPreeditText(null);
                    foreach (var modifier in new[] { KeyModifiers.None, KeyModifiers.Meta, KeyModifiers.Control })
                    {
                        prompt.Focus();
                        var before = deliveries;
                        Return(prompt, modifier);
                        await editor.Pending;
                        check(deliveries == before + 1 && received?.Question is { IsDraft: false } questionResult && questionResult.Text == written &&
                            questionResult.AssistantId == alt.Id && received.Image is not null, $"{modifier} Enter sends the exact image question once to the chosen assistant");
                    }
                    Click(editor, Find<Button>(editor, "Draft"));
                    await editor.Pending;
                    var inset = FrameStyle.SuggestedPadding(editor.Selection.Width, editor.Selection.Height);
                    check(received?.Question is { IsDraft: true, Target: ChatTarget.Temporary } && received.Question.Text == prompt.Text &&
                        received.Image?.Width == editor.Selection.Width + 2 * inset && received.Image.Height == editor.Selection.Height + 2 * inset,
                        "draft handoff includes the decorated selection and edited question");
                    var sent = received?.Image?.Id;
                    Click(editor, Find<Button>(editor, "Send"));
                    await editor.Pending;
                    check(received?.Question is { IsDraft: false, IsExplicit: true } directed && directed.AssistantId == alt.Id &&
                        directed.Text == written, "the send action carries the assistant selected in the editor");
                    KeyPress(editor, Key.Escape);
                    check(editor.Topmost && layers is [true, false, true, false] && canvas.IsFocused,
                        "returning from the question restores the overlay and selection focus");
                    KeyPress(editor, Key.F2);
                    await editor.Pending;
                    await SettleAsync(host, editor);
                    check(Find<TextBox>(editor, "Question").Text == written && Find<TextBlock>(editor, "AssistantName").Text == alt.Name,
                        "F2 restores unsent edits and the chosen assistant when returning to the same image");
                    KeyPress(editor, Key.Escape);
                    KeyPress(editor, Key.Enter);
                    await editor.Pending;
                    check(received?.Action == EditorAction.Copy && received.Image?.Id == sent && sent is not null, "copy and AI use byte-identical flattened PNGs");
                    KeyPress(editor, Key.G);
                    await editor.Pending;
                    await SettleAsync(host, editor);
                    var padding = Find<Slider>(editor, "FramePadding");
                    var shadow = Find<Slider>(editor, "FrameShadow");
                    var fit = Find<Button>(editor, "AutoPadding");
                    await Task.Delay(256);
                    check(fit.Tag is Tone.Accent && padding.Value == inset && shadow.Value == 32 &&
                        Find<TextBlock>(editor, "FrameDimensions").Text == $"{editor.Selection.Width + 2 * inset} × {editor.Selection.Height + 2 * inset} px",
                        "the default live frame shows the exact adaptive size and shadow intensity");
                    Renders.Save(surface, output, "margins" + suffix);
                    Click(editor, fit);
                    check(fit.Tag is Tone.Soft && padding.Value == inset, "switching to a fixed margin starts at the current size");
                    padding.Value = 0;
                    check(shadow.Value == 0 && fit.Tag is Tone.Soft, "dragging margins to zero also clears the shadow slider");
                    shadow.Value = 48;
                    check(padding.Value == inset && fit.Tag is Tone.Accent, "increasing shadow above zero restores automatic margins in the live preview");
                    Click(editor, Find<Button>(editor, "Preset.Sunset"));
                    Click(editor, Find<Button>(editor, "Preset.Transparent"));
                    check(padding.Value == inset && shadow.Value == 48, "transparent backgrounds preserve both sliders");
                    Click(editor, Find<Button>(editor, "Preset.Sunset"));
                    await Task.Delay(270);
                    var paddingPoint = padding.TranslatePoint(new Point(padding.Bounds.Width / 2, 12), editor) ?? throw new InvalidOperationException();
                    Drag(editor, paddingPoint, paddingPoint);
                    check(padding.Value is >= 117 and <= 123, $"clicking the slider track updates preview padding ({padding.Value})");
                    await SettleAsync(host, editor);
                    var thumb = padding.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.Thumb>().Single();
                    var knob = thumb.TranslatePoint(new Point(8, 8), editor) ?? throw new InvalidOperationException();
                    Drag(editor, knob, knob + new Point(56, 0));
                    check(padding.Value > 150, $"dragging the thumb updates the same setting ({padding.Value})");
                    padding.Value = 64;
                    await SettleAsync(host, editor);
                    var stage = Find<Border>(editor, "FrameSurface");
                    check(stage.IsEffectivelyVisible && !tools.IsVisible && Find<Control>(editor, "FrameSample").Bounds.Width >= 500,
                        "framing hides unrelated controls and allocates a large live preview");
                    await Task.Delay(260);
                    Renders.Save(surface, output, "frame" + suffix);
                    KeyPress(editor, Key.Escape);
                    KeyPress(editor, Key.Enter);
                    await editor.Pending;
                    check(received?.Image?.Id == sent, "canceling a frame leaves the original annotated crop identical");
                    Click(editor, Find<Button>(editor, "Style"));
                    await editor.Pending;
                    await SettleAsync(host, editor);
                    Click(editor, Find<Button>(editor, "Preset.Solid"));
                    await SettleAsync(host, editor);
                    Find<TextBox>(editor, "FrameColor").Text = "#25";
                    await SettleAsync(host, editor);
                    check(!Find<Button>(editor, "ApplyFrame").IsEnabled, "a malformed solid color disables Apply");
                    Find<TextBox>(editor, "FrameColor").Text = "#FEDAC3";
                    Find<Slider>(editor, "FramePadding").Value = 54;
                    Find<CheckBox>(editor, "RememberFrame").IsChecked = true;
                    await SettleAsync(host, editor);
                    Click(editor, Find<Button>(editor, "ApplyFrame"));
                    await SettleAsync(host, editor);
                    KeyPress(editor, Key.Enter);
                    await editor.Pending;
                    using var framed = received!.Image!.Open(22);
                    check(settings.HasFrame && settings.FramePadding == 54 && settings.Backdrop == Backdrop.Solid &&
                        framed.Width == editor.Selection.Width + 108 && framed.Height == editor.Selection.Height + 108 &&
                        framed.GetPixel(0, 0) == SKColor.Parse("#FEDAC3"), "saved presentation settings control the actual clipboard output");
                    var styled = received.Image.Id;
                    KeyPress(editor, Key.F2);
                    await editor.Pending;
                    await SettleAsync(host, editor);
                    check(Find<TextBox>(editor, "Question").Text != written, "a different exported image starts a fresh question");
                    Click(editor, Find<Button>(editor, "Draft"));
                    await editor.Pending;
                    check(received.Image.Id == styled && canvas.Scene.Marks.Length == 4, "AI uses the same framed PNG and editable marks remain intact");
                }
                finally { if (editor.IsVisible) editor.Close(); }
            }
            await QuickAskChecks.RunAsync(host, assistant, output, check);
            await VerifyQuestionSubmitAsync(host, source, assistant, check);
            await MonitorChecksAsync(host, source, assistant, check);
            EditorResult? pendingScroll = null;
            var handoffs = 0;
            var targetSize = new Size(1254, 706);
            var pending = new EditorWindow(Pixels.Decode(source), new FrameletSettings { Motion = MotionChoice.Full }, () => assistant,
                (_, value, _) => { handoffs++; pendingScroll = value; return Task.FromResult(true); }, new PixelRect(0, 0, 1254, 706));
            pending.Show();
            try
            {
                await SettleAsync(host, pending);
                var canvas = Find<PixelCanvas>(pending, "Canvas");
                var surface = Find<Panel>(pending, "Editor");
                var exitStarted = false;
                var blocked = false;
                var sizeAtExit = default(Size);
                var uncovered = false;
                // Sample the actual start of dismissal. A busy test runner can resume a
                // Task continuation after the entire 99 ms visual transition has elapsed.
                surface.PropertyChanged += (_, change) =>
                {
                    if (change.Property != InputElement.IsHitTestVisibleProperty || surface.IsHitTestVisible) return;
                    exitStarted = pending.IsVisible;
                    blocked = canvas.IsBlocked;
                    sizeAtExit = pending.ClientSize;
                    KeyPress(pending, Key.F2);
                };
                pending.SizeChanged += (_, change) =>
                {
                    if (pending.IsVisible && change.NewSize != targetSize) uncovered = true;
                };
                KeyPress(pending, Key.J);
                check(pendingScroll is null, "J before selection waits for the user to define a region");
                Drag(pending, new(160, 121), new(482, 496));
                await pending.Pending;
                await AppearanceChecks.UntilAsync(host, () => !pending.IsVisible);
                check(pendingScroll is { Action: EditorAction.Scroll, Scroll: not null, Image: null, Sample: not null } && handoffs == 1,
                    $"J issues one scroll handoff with an editable seed (deliveries: {handoffs}, action: {pendingScroll?.Action})");
                check(exitStarted && blocked, $"the retiring overlay blocks input before closing (visible: {exitStarted}, blocked: {blocked})");
                check(sizeAtExit == targetSize && !uncovered, $"the closing overlay covers the display at every step (entry: {sizeAtExit}, resized: {uncovered})");
                check(pendingScroll?.Action == EditorAction.Scroll && handoffs == 1, "a second shortcut does not reopen a retiring editor");
            }
            finally { if (pending.IsVisible) pending.Close(); }
            var narrow = new EditorWindow(Pixels.Decode(source), new FrameletSettings(), () => assistant, (_, _, _) => Task.FromResult(false))
            { Width = 505, Height = 465 };
            narrow.Show();
            try
            {
                await SettleAsync(host, narrow);
                KeyPress(narrow, Key.R);
                await SettleAsync(host, narrow);
                var surface = Find<Panel>(narrow, "Editor");
                Renders.Save(surface, output, "narrow");
                var important = new[] { "Copy", "Ask", "Pin", "Tool.Picker", "Tool.Select", "SaveAs", "Fill" };
                foreach (var name in important)
                {
                    var button = Find<Button>(narrow, name);
                    var origin = button.TranslatePoint(default, narrow);
                    check(origin is { X: >= 0, Y: >= 0 } && origin.Value.X + button.Bounds.Width <= narrow.Bounds.Width + .5 &&
                        origin.Value.Y + button.Bounds.Height <= narrow.Bounds.Height + .5, $"narrow editor keeps {name} on screen");
                }
                KeyPress(narrow, Key.F2);
                await narrow.Pending;
                await SettleAsync(host, narrow);
                await Task.Delay(300);
                Renders.Save(surface, output, "narrow-ask");
                var question = Find<TextBox>(narrow, "Question");
                var confirm = Find<Button>(narrow, "Send");
                check(question.IsFocused && question.IsEffectivelyVisible && !Find<Border>(narrow, "QuestionImage").IsVisible &&
                    confirm.TranslatePoint(default, narrow) is { X: > 0 and < 430, Y: > 0 and < 424 },
                    "a narrow prompt keeps keyboard focus and its send action on screen");
                await VerifyCompositionAsync(host, narrow, question, check);
                CompositionClient(question).SetPreeditText(null);
                KeyPress(narrow, Key.Escape);
                KeyPress(narrow, Key.G);
                await narrow.Pending;
                await SettleAsync(host, narrow);
                await Task.Delay(260);
                Renders.Save(surface, output, "narrow-frame");
                check(Find<Button>(narrow, "ApplyFrame").TranslatePoint(default, narrow) is { X: > 0 and < 435, Y: > 0 and < 424 },
                    "a narrow framing panel keeps Apply reachable below the scrolling settings");
            }
            finally { narrow.Close(); }
        }
        finally { LocaleManager.CurrentLocale = previous; }
    }

    private static async Task VerifyQuestionSubmitAsync(IModTestContext host, byte[] source, AssistantLabel assistant, Action<bool, string> check)
    {
        foreach (var canSend in new[] { false, true })
        {
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var received = new List<EditorResult>();
            var settings = new FrameletSettings { CanSend = canSend, Motion = MotionChoice.Off };
            var editor = new EditorWindow(Pixels.Decode(source), settings, () => assistant, (_, result, _) =>
            {
                received.Add(result);
                return gate.Task;
            }) { Width = 525, Height = 480 };
            try
            {
                editor.Show();
                await SettleAsync(host, editor);
                KeyPress(editor, Key.F2);
                await editor.Pending;
                await SettleAsync(host, editor);
                var input = Find<TextBox>(editor, "Question");
                editor.KeyPress(Key.Tab, RawInputModifiers.Shift, PhysicalKey.Tab, null);
                editor.KeyRelease(Key.Tab, RawInputModifiers.Shift, PhysicalKey.Tab, null);
                var accepted = input.Text;
                check(input.IsFocused && input.SelectedText == Prompts.Compose(Recipe.Summarize, settings, 0, 0),
                    "a platform Shift+Tab selects the last recipe in the narrow editor");
                if (!canSend) { editor.KeyTextInput("One image"); accepted = "One image"; }
                var shortcut = Find<TextBlock>(editor, "QuestionShortcut");
                check(shortcut.Text!.Contains(canSend ? Of("发送", "send") : Of("草稿", "draft")) && shortcut.Text.Contains("Shift") && shortcut.Text.Contains("Tab"),
                    "the shortcut matches the actual primary action and explains Shift+Enter");
                editor.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                editor.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Return(input);
                KeyPress(editor, Key.Enter, KeyModifiers.Control);
                check(!string.IsNullOrWhiteSpace(accepted) && received is [{ Question: { } question, Image: not null }] &&
                    question.Text == accepted && question.IsDraft != canSend,
                    $"only one handoff during pending delivery, honoring draft-only mode (CanSend={canSend})");
            }
            finally
            {
                gate.TrySetResult(false);
                await editor.Pending;
                editor.Close();
            }
        }
    }

    private static void Return(TextBox input, KeyModifiers modifiers = default) => Press(input, Key.Enter, modifiers);

    private static bool Press(TextBox input, Key key, KeyModifiers modifiers = default)
    {
        var down = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers };
        input.RaiseEvent(down);
        input.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = key, KeyModifiers = modifiers });
        return down.Handled;
    }

    private static TextInputMethodClient CompositionClient(TextBox input)
    {
        var request = new TextInputMethodClientRequestedEventArgs { RoutedEvent = InputElement.TextInputMethodClientRequestedEvent };
        input.RaiseEvent(request);
        return request.Client ?? throw new InvalidOperationException("The question did not expose an input method client.");
    }

    private static async Task VerifyCompositionAsync(IModTestContext host, Window window, TextBox input, Action<bool, string> check)
    {
        var client = CompositionClient(input);
        input.CaretIndex = input.Text?.Length ?? 0;
        input.SelectionStart = input.SelectionEnd = input.CaretIndex;
        client.SetPreeditText("hai an", 6);
        await SettleAsync(host, window);
        var caret = client.CursorRectangle;
        var view = client.TextViewVisual;
        var origin = view?.TranslatePoint(caret.Position, input);
        check(client.SupportsPreedit && Kit.IsComposing(input) && !window.Topmost && caret.Height > 0 &&
            origin is { X: >= 0, Y: >= 0 } && origin.Value.X < input.Bounds.Width && origin.Value.Y < input.Bounds.Height,
            $"the native IME client anchors composed text inside the visible question field ({origin}, caret {caret.Size})");
    }

    private static async Task MonitorChecksAsync(IModTestContext host, byte[] source, AssistantLabel assistant, Action<bool, string> check)
    {
        var main = new PixelRect(0, 0, 1280, 720);
        var left = new PixelRect(-900, -70, 900, 650);
        var top = new PixelRect(0, -720, 1280, 720);
        var others = DisplayShade.OtherScreens(main, [main, left, left, top, new(3, 0, 1260, 700)]);
        check(others.SequenceEqual([left, top]), "overlapping and mirrored displays cannot cover the active editor twice");
        var settings = new FrameletSettings();
        var editor = new EditorWindow(Pixels.Decode(source), settings, () => assistant, (_, _, _) => Task.FromResult(false), main);
        var requests = new List<PixelPoint?>();
        editor.SwitchRequested += (_, point) => requests.Add(point);
        editor.Show();
        var shade = new DisplayShade(left, 1, Kit.For(settings), settings.DimPercent, host.Services.GetRequiredService<IWindowHelper>(), editor.SwitchDisplay);
        shade.Show();
        try
        {
            await SettleAsync(host, shade);
            Drag(shade, new(42, 85), new(42, 85));
            check(shade.ClientSize == new Size(left.Width, left.Height) && !shade.ShowActivated && requests is [var p] && p is { } target && left.Contains(target),
                "a full, non-activating mask targets the selected negative-origin monitor");
            var canvas = Find<PixelCanvas>(editor, "Canvas");
            canvas.Select(new(28, 34, 360, 220));
            var original = editor.Selection;
            var tools = Find<Border>(editor, "Tools");
            var grip = Find<Border>(editor, "ToolGrip");
            var header = Find<Border>(editor, "Header");
            await Task.Delay(260);
            var start = grip.TranslatePoint(new Point(9, 12), editor) ?? throw new InvalidOperationException();
            Drag(editor, start, new(1265, 10));
            await SettleAsync(host, editor);
            var end = tools.TranslatePoint(default, editor) ?? throw new InvalidOperationException();
            check(end.X > 100 && end.Y <= 15 && end.X + tools.Bounds.Width <= 1280 && header.Bounds.Top > 600 && editor.Selection == original,
                $"dragging the toolbar to the edge clamps it and moves header out of the way ({end}; header {header.Bounds.Top})");
            KeyPress(editor, Key.F4);
            check(!tools.IsHitTestVisible && !header.IsHitTestVisible, "F4 releases both toolbar hit areas before fading them out");
            await AppearanceChecks.UntilAsync(host, () => !tools.IsVisible && !header.IsVisible);
            check(!tools.IsVisible && !header.IsVisible && canvas.IsVisible, "F4 hides all chrome without dropping the overlay");
            KeyPress(editor, Key.F4);
            canvas.Select(default);
            foreach (var dock in new[] { ToolbarDock.Top, ToolbarDock.Bottom, ToolbarDock.Auto })
            {
                settings.Dock = dock;
                canvas.Select(original);
                await SettleAsync(host, editor);
                var y = Canvas.GetTop(tools);
                check(dock switch { ToolbarDock.Top => y is >= 0 and < 24, ToolbarDock.Bottom => y > 600, _ => y is > 75 and < 550 },
                    $"toolbar placement follows the {dock} preference after a fresh selection ({y})");
            }
            canvas.SetText(new SKPoint(36, 80), -1, "Keep this note");
            editor.SwitchDisplay(top.Center);
            check(requests.Count == 1 && canvas.Scene.Marks.Length == 1, "another display cannot discard a selection or its annotations");
            editor.DetachDisplay(new(-1280, 30, 1280, 650), 1);
            await SettleAsync(host, editor);
            check(editor.DesktopBounds is null && !editor.Topmost && editor.CanResize && !canvas.IsFrozen && editor.Position.X < 0 &&
                editor.Selection == new Box(28, 34, 360, 220) && canvas.Scene.Marks[0].Text == "Keep this note",
                "monitor removal moves the original editable crop into a normal window");
        }
        finally { shade.Close(); editor.Close(); }
    }

}
