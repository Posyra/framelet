using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Everywhere.I18N;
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
        var assistant = new AssistantLabel(Guid.NewGuid(), "Studio Vision");
        try
        {
            foreach (var chinese in new[] { false, true })
            {
                LocaleManager.CurrentLocale = chinese ? LocaleName.ZhHans : LocaleName.En;
                var settings = new FrameletSettings { Theme = chinese ? ThemeChoice.Dark : ThemeChoice.Light, TextSize = 31, StrokeWidth = 6, PenColor = "#FF603E" };
                var suffix = chinese ? ".zh-Hans" : "";
                EditorResult? received = null;
                var editor = new EditorWindow(Pixels.Decode(source), settings, () => assistant, (_, result, _) =>
                {
                    received = result;
                    return Task.FromResult(false);
                }, new PixelRect(0, 0, 1254, 706), isNewCapture: true);
                var layers = new List<bool>();
                editor.TextInputModeChanged += layers.Add;
                editor.Show();
                try
                {
                    await SettleAsync(host, editor);
                    var surface = Find<Panel>(editor, "Editor");
                    var canvas = Find<PixelCanvas>(editor, "Canvas");
                    editor.MouseMove(new Point(340, 333));
                    await SettleAsync(host, editor);
                    Renders.Save(surface, output, "select" + suffix);
                    Drag(editor, new(128, 104), new(1004, 521));
                    await SettleAsync(host, editor);
                    check(editor.Selection.Width is >= 1166 and <= 1170 && canvas.Document.Current.Marks.Length == 0,
                        $"headless editor maps desktop selection to backing resolution ({editor.Selection.Width} px)");
                    var tools = Find<Border>(editor, "Tools");
                    var toolbar = tools.TranslatePoint(default, surface);
                    check(tools.IsVisible && toolbar?.Y >= 520 && toolbar?.X + tools.Bounds.Width <= 1254,
                        $"editor actions fit below the selection ({toolbar?.X:0}, {toolbar?.Y:0}, {tools.Bounds.Width:0} × {tools.Bounds.Height:0})");
                    Click(editor, Find<Button>(editor, "Tool.Rectangle"));
                    Drag(editor, new(195, 208), new(610, 476));
                    KeyPress(editor, Key.N);
                    Drag(editor, new(197, 211), new(197, 211));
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
                    Drag(editor, new(692, 223), new(608, 283));
                    editor.MouseMove(new Point(920, 472));
                    await SettleAsync(host, editor);
                    check(canvas.Scene.Marks is [{ Tool: Tool.Rectangle }, { Tool: Tool.Step }, { Tool: Tool.Text }, { Tool: Tool.Arrow }],
                        "mouse toolbar and keyboard tools commit four visible annotations");
                    Renders.Save(surface, output, "editor" + suffix);
                    Click(editor, Find<Button>(editor, "Ask"));
                    await editor.Pending;
                    await SettleAsync(host, editor);
                    var prompt = Find<TextBox>(editor, "Question");
                    check(!editor.Topmost && layers is [true, false, true] && prompt.IsFocused,
                        "the overlay yields its level before the question input gains focus");
                    var composition = prompt.GetVisualDescendants().OfType<TextPresenter>().First();
                    composition.PreeditText = "hai an";
                    KeyPress(editor, Key.Enter, KeyModifiers.Meta);
                    KeyPress(editor, Key.Escape);
                    check(prompt.IsFocused && !editor.Topmost && received is null,
                        "unconfirmed Chinese input cannot close the panel, submit or create a draft");
                    composition.PreeditText = null;
                    check(received is null && prompt.Text?.Length > 8, "F2 preview does not publish or mutate a chat");
                    Click(editor, Find<Button>(editor, "Recipe.Translate"));
                    check(prompt.Text?.Contains(Of("简体中文", "English")) == true, "translation recipe sets the target language");
                    Click(editor, Find<Button>(editor, "Recipe.Custom"));
                    prompt.Text = Of("我要把这张照片裁成竖版海报。如何保留标注的电车和远处的海岸线？", "How could I crop this into a vertical poster while keeping the marked tram and the coastline in view?");
                    prompt.CaretIndex = prompt.Text.Length;
                    prompt.SelectionStart = prompt.SelectionEnd = prompt.CaretIndex;
                    await SettleAsync(host, editor);
                    Renders.Save(surface, output, "ask" + suffix);
                    if (chinese) Renders.Save(surface, output, "ask-high", 1.5);
                    Click(editor, Find<Button>(editor, "Draft"));
                    await editor.Pending;
                    check(received?.Question is { IsDraft: true, Target: ChatTarget.Temporary } && received.Question.Text == prompt.Text &&
                        received.Image?.Width == editor.Selection.Width && received.Image.Height == editor.Selection.Height,
                        "draft handoff includes exactly the selected region and edited question");
                    var sent = received?.Image?.Id;
                    KeyPress(editor, Key.Escape);
                    check(editor.Topmost && layers is [true, false, true, false] && canvas.IsFocused,
                        "returning from the question restores the overlay and selection focus");
                    KeyPress(editor, Key.Enter);
                    await editor.Pending;
                    check(received?.Action == EditorAction.Copy && received.Image?.Id == sent && sent is not null, "copy and AI use byte-identical flattened PNGs");
                    KeyPress(editor, Key.G);
                    await editor.Pending;
                    await SettleAsync(host, editor);
                    Click(editor, Find<Button>(editor, "Preset.Sunset"));
                    Find<Slider>(editor, "FramePadding").Value = 64;
                    await SettleAsync(host, editor);
                    var stage = Find<Border>(editor, "FrameSurface");
                    check(stage.IsEffectivelyVisible && !tools.IsVisible && Find<Control>(editor, "FrameSample").Bounds.Width >= 500,
                        "framing hides unrelated controls and allocates a large live preview");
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
                    Click(editor, Find<Button>(editor, "Draft"));
                    await editor.Pending;
                    check(received.Image.Id == styled && canvas.Scene.Marks.Length == 4, "AI uses the same framed PNG and editable marks remain intact");
                }
                finally { if (editor.IsVisible) editor.Close(); }
            }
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
                KeyPress(narrow, Key.G);
                await narrow.Pending;
                await SettleAsync(host, narrow);
                Renders.Save(surface, output, "narrow-frame");
                check(Find<Button>(narrow, "ApplyFrame").TranslatePoint(default, narrow) is { X: > 0 and < 435, Y: > 0 and < 424 },
                    "a narrow framing panel keeps Apply reachable below the scrolling settings");
            }
            finally { narrow.Close(); }
        }
        finally { LocaleManager.CurrentLocale = previous; }
    }
}
