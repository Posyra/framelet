using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using static Posyra.Framelet.Core.Tr;
using static Posyra.Framelet.Ui.Kit;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

internal sealed record AssistantLabel(Guid? Id, string Name, VisionTarget? Vision = null,
    Func<IReadOnlyList<AssistantLabel>>? Choices = null)
{
    public AssistantLabel? CurrentChat { get; init; }
    public AssistantLabel For(ChatTarget target) => target == ChatTarget.Current && CurrentChat is not null ? CurrentChat : this;
    public bool SupportsImages => Id is not null && Vision?.IsImageEnabled != false;
    public string DisplayName => Vision is null || Vision.Name == Name ? Name : $"{Name} → {Vision.Name}";
}

internal static class RecipeIcons
{
    public static Glyph For(Recipe recipe) => recipe switch
    {
        Recipe.Explain => Glyph.Sparkles, Recipe.Ocr => Glyph.TextRecognition, Recipe.Translate => Glyph.Language,
        Recipe.Table => Glyph.Table, Recipe.Solve => Glyph.Code, Recipe.Summarize => Glyph.AlignLeft, _ => Glyph.Pencil
    };
}

/// <summary>Editor-local state. Never share unfinished text with another image or serialize it to settings.</summary>
internal sealed class QuestionDraft(string id, Recipe recipe, ChatTarget destination)
{
    public string ImageId { get; } = id;
    public Recipe Recipe { get; set; } = recipe;
    public ChatTarget Destination { get; set; } = destination;
    public Guid? ChosenAssistant { get; set; }
    public Dictionary<Recipe, string> Prompts { get; } = [];
}

/// <summary>Both the thumbnail and the enlarged proof come from the exact flattened clip passed to the host.</summary>
internal sealed partial class QuestionPanel : Border, IDisposable
{
    // Keyboard order must be identical to the wrapping row, including customized defaults.
    private static readonly Recipe[] RecipeOrder = Enum.GetValues<Recipe>().OrderByDescending(r => r == Recipe.Custom).ToArray();
    private readonly PixelSize _sourceSize;
    private readonly Kit _kit;
    private readonly FrameletSettings _settings;
    private readonly AssistantLabel _initial;
    private AssistantLabel _assistant;
    private readonly TextBlock _assistantName, _policy, _shortcut;
    private readonly Button _save;
    private readonly Grid _actions;
    private readonly Button _chooseAssistant;
    private Border? _picker;
    private readonly TextBox _question;
    private readonly Button _send, _target;
    private readonly TextBlock _destination, _count;
    private readonly Dictionary<Recipe, Button> _recipes = [];
    private readonly Bitmap _image;
    private readonly string _extra;
    private readonly Action<Question> _submit;
    private readonly QuestionDraft _draft;
    private readonly Grid _split;
    private readonly Border _main, _preview;
    private readonly Button _attachment;
    private readonly Panel _stage;
    private readonly ScrollViewer _form;
    private readonly StackPanel _input;
    private readonly Control _sparkle;
    private readonly Grid _metrics;
    private Border? _detail;
    private bool? _wide;
    private bool _disposed;

    public QuestionPanel(Kit kit, FrameletSettings settings, Clip clip, Bitmap image, AssistantLabel assistant, QuestionDraft draft,
        Action<Question> submit, Action cancel)
    {
        _kit = kit;
        _settings = settings;
        _initial = assistant;
        _assistant = draft.ChosenAssistant is { } id ? assistant.Choices?.Invoke().FirstOrDefault(item => item.Id == id) ??
            new(null, Of("助手已移除，请重新选择", "Assistant removed · Choose again")) : assistant.For(draft.Destination);
        _submit = submit;
        _draft = draft;
        _image = image;
        _sourceSize = new PixelSize(clip.Width, clip.Height);
        _extra = Prompts.Extra(settings, clip.Width, clip.Height);
        Background = kit.Scrim;
        this.Named("AskPanel");
        _question = kit.Input(Of("想了解选区里的什么？", "What would you like to know about this image?"), true).Named("Question");
        AutomationProperties.SetHelpText(_question, Of("Tab 切换模板，Shift+Tab 返回上一项，F6 切换控件组。",
            "Tab for next recipe, Shift+Tab for previous, F6 to move between sections."));
        _question.Height = 118;
        _question.LineHeight = 22;
        _question.FontSize = 14.5;
        _question.MaxLength = 16_000;
        _question.Background = Brushes.Transparent;
        _question.BorderThickness = default;
        _question.Padding = new Thickness(12, 10, 12, 5);
        _question.CornerRadius = new CornerRadius(12);
        _destination = kit.Text(Prompts.Target(draft.Destination), 12, kit.Accent, FontWeight.Medium);
        _target = kit.Surface(Row(5, kit.Icon(Glyph.Messages, 15, kit.Accent), _destination, kit.Icon(Glyph.SwitchHorizontal, 14, kit.Accent)),
            Of("切换对话目标", "Switch chat destination"), CycleTarget, Tone.Accent).Named("Target");
        HintTip.Set(_target, Of("切换临时、新建或当前对话", "Cycle between temporary, new and current chat"));
        _target.Padding = new Thickness(9, 6);
        _send = kit.Button(Glyph.Send, Of("发送", "Send"), Of("发送至所选助手  Enter 或 ⌘ / Ctrl + Enter", "Send to the selected assistant  Enter or ⌘ / Ctrl + Enter"),
            () => Submit(false), Tone.Solid, 39).Named("Send");
        _save = kit.Button(Glyph.MessageCirclePlus, Of("放入草稿", "Create draft"), Of("只放入聊天，不发送", "Review in chat without sending"),
            () => Submit(true), Tone.Soft, 39).Named("Draft");
        _count = kit.Text("", 11, kit.Muted, FontWeight.Medium);
        _question.TextChanged += (_, _) => UpdateInput();
        var header = Columns("Auto,*,Auto", 9, Brand.Mark(30), kit.Text(Of("询问 Everywhere", "Ask Everywhere"), 19, kit.Ink, FontWeight.SemiBold),
            kit.Button(Glyph.X, null, Of("返回编辑  Esc", "Back to editing  Esc"), cancel, height: 30).Named("CloseAsk"));
        _assistantName = kit.Text("", 12.5, kit.Ink, FontWeight.Medium).Named("AssistantName");
        var choose = Of("切换本次提问使用的助手", "Choose an assistant for this image");
        _chooseAssistant = kit.Surface(Columns("*,Auto", 5, _assistantName, kit.Icon(Glyph.ChevronDown, 14, kit.Muted)),
            choose, OpenAssistants, Tone.Soft).Named("ChooseAssistant");
        _chooseAssistant.Padding = new Thickness(9, 6);
        _sparkle = kit.Icon(Glyph.Sparkles, 17, kit.Iris.Ink);
        var recipes = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var kind in RecipeOrder)
        {
            var item = kit.Button(RecipeIcons.For(kind), Prompts.Name(kind), Prompts.Name(kind), () => Choose(kind), Tone.Soft, 31, 15).Named("Recipe." + kind);
            item.Margin = new Thickness(0, 0, 6, 6);
            item.Padding = new Thickness(9, 0);
            item.CornerRadius = new CornerRadius(10);
            _recipes.Add(kind, item);
            recipes.Children.Add(item);
        }
        _shortcut = kit.Text("", 11, kit.Muted).Named("QuestionShortcut");
        _shortcut.TextWrapping = TextWrapping.Wrap;
        _shortcut.TextTrimming = TextTrimming.None;
        _shortcut.TextAlignment = TextAlignment.Right;
        _metrics = Columns("Auto,*", 5, _count, _shortcut);
        _shortcut.HorizontalAlignment = HorizontalAlignment.Right;
        _metrics.Margin = new Thickness(12, 0, 12, 9);
        var field = new Border
        {
            CornerRadius = new CornerRadius(14), Background = kit.Ground, BorderThickness = new Thickness(1.25),
            BorderBrush = kit.Line, Child = Col(3, _question, _metrics)
        }.Named("QuestionField");
        _question.GotFocus += (_, _) => field.BorderBrush = kit.Accent;
        _question.LostFocus += (_, _) => field.BorderBrush = kit.Line;
        var inspect = Of("放大查看选区", "Inspect selection");
        _preview = Preview(clip, inspect, cancel);
        var thumbnail = new Border { Height = 30, Width = 52, Child = new Image { Source = image, Stretch = Stretch.Uniform },
            Background = kit.Raised, CornerRadius = new CornerRadius(7), ClipToBounds = true };
        _attachment = kit.Surface(thumbnail, inspect, ShowDetail, Tone.Soft).Named("InspectSmall");
        HintTip.Set(_attachment, $"{inspect}   {clip.Dimensions} px");
        var identity = Columns("Auto,*,Auto", 7, new Panel { Children = { _sparkle, _attachment } }, _chooseAssistant, _target);
        _input = Col(10, identity, recipes, field);
        if (_extra.Length > 0)
        {
            var extra = kit.Text(_extra, 12, kit.Muted, wrap: true).Named("ExtraInstructions");
            _input.Children.Add(Col(4, kit.Text(Of("附加指令", "Additional instructions"), 12, kit.Ink, FontWeight.SemiBold), extra));
        }
        _policy = kit.Text("", 11.5, kit.Muted, wrap: true).Named("QuestionPolicy");
        _input.Children.Add(Columns("Auto,*", 6, kit.Icon(Glyph.ShieldCheck, 15, kit.Accent), _policy).Margin(2));
        _form = Scroll(_input);
        _actions = Columns("*,*", 8, _save, _send);
        UpdateAssistant();
        var right = Rows("Auto,*,Auto", 14, header, _form, _actions);
        right.Margin = new Thickness(3, 3, 5, 4);
        _split = Columns("*,416", 20, _preview, right);
        _main = kit.Card(_split, 23, 16, kit.Paper, true).Named("QuestionSurface");
        _main.Margin = new Thickness(14);
        _main.MaxWidth = 948;
        _main.MaxHeight = 454;
        _stage = new Panel { Children = { _main } };
        Child = _stage;
        kit.Motion.Enter(this, y: 0, duration: 136);
        kit.Motion.Enter(_main, y: 10, scale: .975, duration: 245);
        kit.Motion.Enter(recipes, y: 4, delay: 35, duration: 205);
        Choose(draft.Recipe, false);
    }

    private void Choose(Recipe recipe, bool focus = true)
    {
        if (focus) Remember();
        _draft.Recipe = recipe;
        foreach (var (key, button) in _recipes) _kit.SetTone(button, key == recipe ? Tone.Accent : Tone.Soft);
        _question.Text = _draft.Prompts.TryGetValue(recipe, out var saved) ? saved :
            Prompts.Compose(recipe, _settings, _sourceSize.Width, _sourceSize.Height);
        UpdateInput();
        if (focus) FocusInput();
    }

    public bool HandleNavigation(Key key, KeyModifiers modifiers)
    {
        if (_disposed || _picker is not null || _detail is not null || modifiers is not (KeyModifiers.None or KeyModifiers.Shift)) return false;
        var back = modifiers == KeyModifiers.Shift;
        var inRecipes = _question.IsFocused || _recipes.Values.Any(button => button.IsFocused);
        if (key == Key.Tab && inRecipes)
        {
            var index = Array.IndexOf(RecipeOrder, _draft.Recipe);
            Choose(RecipeOrder[(index + (back ? RecipeOrder.Length - 1 : 1)) % RecipeOrder.Length]);
            return true;
        }
        // Tab is reserved in the prompt. Keep the rest of the form keyboard accessible.
        if (key != Key.F6) return false;
        var section = inRecipes ? 1 : _save.IsFocused || _send.IsFocused ? 2 : 0;
        switch ((section + (back ? 2 : 1)) % 3)
        {
            case 0: _chooseAssistant.Focus(NavigationMethod.Tab); break;
            case 1: FocusInput(false); break;
            case 2: _save.Focus(NavigationMethod.Tab); break;
        }
        return true;
    }

    public static Bitmap ReadPreview(Clip clip)
    {
        using var stream = new MemoryStream(clip.PagePreview ?? clip.Png ?? throw new InvalidDataException("Expected a PNG."), false);
        const int limit = 1600;
        if (Math.Max(clip.Width, clip.Height) <= limit) return new Bitmap(stream);
        return clip.Width >= clip.Height ? Bitmap.DecodeToWidth(stream, limit) : Bitmap.DecodeToHeight(stream, limit);
    }

    private Border Preview(Clip clip, string inspect, Action cancel)
    {
        var k = _kit;
        var head = Columns("Auto,*,Auto", 6, k.Icon(Glyph.Photo, 16, k.Accent), k.Text(Of("选区预览", "Selection preview"), 13, k.Ink, FontWeight.SemiBold),
            k.Button(Glyph.ArrowsDiagonal, null, inspect, ShowDetail, height: 28, iconSize: 16).Named("Inspect"));
        var image = new Image { Source = _image, Stretch = Stretch.Uniform }.Named("QuestionPreview");
        var matte = new Border { CornerRadius = new CornerRadius(11), ClipToBounds = true, Child = image, Background = k.Ground };
        var photo = k.Surface(matte, inspect, ShowDetail).Named("PreviewButton");
        photo.CornerRadius = new CornerRadius(11);
        var framed = new Border
        {
            Child = new Panel { Children = { new SurfaceShadow(11, .68) { IsHitTestVisible = false }, photo } },
            CornerRadius = new CornerRadius(11), Background = k.Paper
        }.Center();
        var area = new Panel { ClipToBounds = false, Children = { framed } };
        area.SizeChanged += (_, e) =>
        {
            var limit = e.NewSize;
            var ratio = Math.Min(1, Math.Min(limit.Width / clip.Width, limit.Height / clip.Height));
            framed.Width = Math.Max(1, Math.Floor(clip.Width * ratio));
            framed.Height = Math.Max(1, Math.Floor(clip.Height * ratio));
        };
        var foot = Columns("*,Auto", 6, k.Text($"{clip.Dimensions} px  ·  PNG", 12, k.Muted, FontWeight.Medium),
            k.Button(Glyph.PhotoEdit, Of("返回标注", "Edit image"), Of("返回编辑  Esc", "Back to editing  Esc"), cancel, Tone.Plain, 30, 15).Named("BackToEdit"));
        return new Border
        {
            Background = Wash(k.Main.Tint, k.Iris.Tint), CornerRadius = new CornerRadius(16), Padding = new Thickness(15, 12),
            Child = Rows("Auto,*,Auto", 10, head, area, foot), ClipToBounds = true
        }.Named("QuestionImage");
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // Choose one preview before first layout. Waiting for SizeChanged exposes both
        // the wide panel and the compact thumbnail for one frame on narrow displays.
        var margin = _main.Margin;
        Reflow(new Size(Math.Clamp(availableSize.Width - margin.Left - margin.Right, 0, _main.MaxWidth),
            Math.Clamp(availableSize.Height - margin.Top - margin.Bottom, 0, _main.MaxHeight)));
        return base.MeasureOverride(availableSize);
    }

    private void Reflow(Size size)
    {
        if (_disposed) return;
        var wide = size.Width >= 820;
        var wasWide = _wide;
        var compact = !wide || size.Height < 430;
        _question.Height = size.Height < 368 ? 76 : compact ? 100 : 126;
        _input.Spacing = compact ? 7 : 10;
        _metrics.IsVisible = size.Height >= 405;
        if (_wide == wide) return;
        _wide = wide;
        if (wasWide.HasValue) _kit.Motion.Enter(wide ? _preview : _attachment, y: 3, duration: 145);
        _preview.IsVisible = wide;
        _attachment.IsVisible = !wide;
        _sparkle.IsVisible = wide;
        _split.ColumnDefinitions = new ColumnDefinitions(wide ? "*,416" : "0,*");
        _split.ColumnSpacing = wide ? 20 : 0;
    }

    private void UpdateInput()
    {
        var length = _question.Text?.Length ?? 0;
        _count.Text = Of($"{length} 字符", $"{length} characters");
        _send.IsEnabled = !string.IsNullOrWhiteSpace(_question.Text);
    }

    private void ShowDetail()
    {
        if (_detail is not null || _disposed) return;
        _kit.Motion.ClearOutgoing(_stage);
        var k = _kit;
        var picture = new Image { Source = _image, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
        var scroll = Scroll(picture);
        scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        var fit = true;
        void Toggle()
        {
            fit = !fit;
            scroll.HorizontalScrollBarVisibility = scroll.VerticalScrollBarVisibility = fit ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
            picture.Stretch = fit ? Stretch.Uniform : Stretch.None;
            k.Motion.Enter(picture, y: 0, scale: fit ? 1.035 : .964, duration: 193);
            picture.Cursor = new Cursor(fit ? StandardCursorType.Hand : StandardCursorType.Arrow);
        }
        picture.Cursor = new Cursor(StandardCursorType.Hand);
        picture.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(picture).Properties.IsLeftButtonPressed) return;
            Toggle();
            e.Handled = true;
        };
        var bar = Columns("*,Auto,Auto", 6, k.Text(Of("检查发送内容", "Review image"), 15, k.Ink, FontWeight.SemiBold),
            k.Button(Glyph.ZoomIn, null, Of("切换适应窗口与原始预览尺寸", "Fit or view preview pixels"), Toggle, Tone.Soft, 31).Named("ZoomProof"),
            k.Button(Glyph.ArrowLeft, Of("返回提问", "Back to question"), "Esc", () => Back(), Tone.Accent, 31).Named("BackToQuestion"));
        _detail = k.Card(Rows("Auto,*", 8, bar, scroll), 17, 12).Named("ImageDetail");
        _detail.Margin = new Thickness(16);
        k.Motion.Present(_main, false, y: 0, scale: .975);
        _stage.Children.Add(_detail);
        k.Motion.Enter(_detail, y: 0, scale: .984, duration: 185);
    }

    public bool Back()
    {
        if (_picker is not null) { CloseAssistants(); return true; }
        if (_detail is null) return false;
        _kit.Motion.Retire(_stage, _detail);
        _detail = null;
        _kit.Motion.Present(_main, true, y: 4, scale: .986);
        FocusInput(selectAll: false);
        return true;
    }

    public void FocusInput(bool selectAll = true)
    {
        if (_disposed || _picker is not null || _detail is not null) return;
        _question.Focus();
        if (selectAll) _question.SelectAll();
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed || _picker is not null || _detail is not null || !_question.IsFocused) return;
            if (_form.Extent.Height <= _form.Viewport.Height + 1) _form.Offset = default;
            else _question.BringIntoView();
        }, DispatcherPriority.Loaded);
    }

    private void CycleTarget()
    {
        _draft.Destination = (ChatTarget)(((int)_draft.Destination + 1) % 3);
        _destination.Text = Prompts.Target(_draft.Destination);
        if (_draft.ChosenAssistant is null) _assistant = _initial.For(_draft.Destination);
        UpdateAssistant();
        _kit.Motion.Enter(_destination, y: 2, duration: 115);
    }

    public bool HandleEnter(KeyModifiers modifiers)
    {
        // Leave Enter on a focused button or in the assistant search to that control.
        // Shift+Enter must reach TextBox so selection, undo and newline handling stay native.
        if (_disposed || _picker is not null || _detail is not null || IsComposing(_question)) return false;
        var plain = modifiers == KeyModifiers.None;
        if (plain ? !_question.IsFocused : modifiers is not (KeyModifiers.Meta or KeyModifiers.Control)) return false;
        if (!plain || !string.IsNullOrWhiteSpace(_question.Text)) Submit(!_send.IsVisible);
        return true;
    }

    private void Submit(bool draft)
    {
        if (_disposed || _picker is not null || _detail is not null || IsComposing(_question)) return;
        var text = _question.Text?.Trim() ?? "";
        if (!draft && (text.Length == 0 || !_settings.CanSend || _assistant.Id is null || !_send.IsVisible)) return;
        _submit(new Question(Prompts.WithExtra(text, _extra), _draft.Destination, draft, _assistant.Id, _assistant.Vision, _draft.ChosenAssistant.HasValue));
    }

    private void Remember() => _draft.Prompts[_draft.Recipe] = _question.Text ?? string.Empty;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Remember();
        _image.Dispose();
    }
}
