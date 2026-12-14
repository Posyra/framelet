using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using static Posyra.Framelet.Core.Tr;
using static Posyra.Framelet.Ui.Kit;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

internal sealed record AssistantLabel(Guid? Id, string Name, VisionTarget? Vision = null);

/// <summary>The preview is made from the exact flattened clip passed to the host.</summary>
internal sealed class QuestionPanel : Border, IDisposable
{
    private readonly Kit _kit;
    private readonly FrameletSettings _settings;
    private readonly AssistantLabel _assistant;
    private readonly TextBox _question;
    private readonly Button _send, _target;
    private readonly Dictionary<Recipe, Button> _recipes = [];
    private readonly Bitmap? _thumbnail;
    private readonly string _extra;
    private readonly Action<Question> _submit;
    private ChatTarget _destination;
    private string _custom = string.Empty;
    private Recipe _recipe;

    public QuestionPanel(Kit kit, FrameletSettings settings, Clip clip, AssistantLabel assistant, Action<Question> submit, Action cancel)
    {
        _kit = kit;
        _settings = settings;
        _assistant = assistant;
        _submit = submit;
        _destination = settings.Chat;
        _extra = Prompts.Extra(settings, clip.Width, clip.Height);
        _recipe = settings.DefaultRecipe;
        _custom = Prompts.Compose(Recipe.Custom, settings, clip.Width, clip.Height);
        _question = kit.Input(Of("针对选区提问…", "Ask about this selection…"), true).Named("Question");
        _question.Height = 100;
        _question.LineHeight = 20;
        _question.MaxLength = 16_000;
        _target = kit.Button(null, Prompts.Target(_destination), Of("切换对话目标", "Switch chat destination"), CycleTarget, Tone.Accent, 28).Named("Target");
        _send = kit.Button(Glyph.Send, Of("发送", "Send"), Of("发送至当前助手  ⌘ / Ctrl + Enter", "Send to the selected assistant  ⌘ / Ctrl + Enter"),
            () => Submit(false), Tone.Solid, 38).Named("Send");
        _send.IsVisible = settings.CanSend && assistant.Id is not null && assistant.Vision?.IsImageEnabled != false;
        var draft = kit.Button(Glyph.MessageCirclePlus, Of("放入草稿", "Create draft"), Of("只放入聊天，不发送", "Review in chat without sending"),
            () => Submit(true), _send.IsVisible ? Tone.Soft : Tone.Solid, 38).Named("Draft");
        _question.TextChanged += (_, _) => _send.IsEnabled = !string.IsNullOrWhiteSpace(_question.Text);
        var heading = Columns("Auto,*,Auto", 9, Brand.Mark(28), kit.Text(Of("询问 EveryWhere", "Ask EveryWhere"), 17, kit.Ink, FontWeight.SemiBold),
            kit.Button(Glyph.X, null, Of("返回编辑  Esc", "Back to editing  Esc"), cancel, height: 30).Named("CloseAsk"));
        var preview = new Border { Width = 80, Height = 56, ClipToBounds = true, CornerRadius = new CornerRadius(8), Background = kit.Ground };
        if (clip.Thumbnail is { } bytes)
        {
            using var stream = new MemoryStream(bytes, false);
            _thumbnail = new Bitmap(stream);
            preview.Child = new Image { Source = _thumbnail, Stretch = Stretch.Uniform };
        }
        var model = assistant.Id is null ? Of("未选助手 · 可先创建草稿", "No assistant · Draft available") : assistant.Name;
        var imageLine = Columns("Auto,*", 11, preview, Col(4, kit.Text(model, 13, kit.Ink, FontWeight.SemiBold),
            kit.Text($"PNG   ·   {clip.Dimensions} px", 12, kit.Muted)).CenterLeft());
        var recipes = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var kind in Enum.GetValues<Recipe>())
        {
            var icon = kind switch
            {
                Recipe.Explain => Glyph.Sparkles, Recipe.Ocr => Glyph.TextRecognition, Recipe.Translate => Glyph.Language,
                Recipe.Table => Glyph.Table, Recipe.Solve => Glyph.Code, Recipe.Summarize => Glyph.AlignLeft, _ => Glyph.Pencil
            };
            var item = kit.Button(icon, Prompts.Name(kind), Prompts.Name(kind), () => Choose(kind), Tone.Soft, 30, 14).Named("Recipe." + kind);
            item.Margin = new Thickness(0, 0, 5, 6);
            item.Padding = new Thickness(8, 0);
            _recipes.Add(kind, item);
            recipes.Children.Add(item);
        }
        var title = Columns("*,Auto", 8, kit.Text(Of("提问方式", "Quick actions"), 12, kit.Muted, FontWeight.Medium), _target);
        var input = Col(7, title, recipes, _question);
        if (_extra.Length > 0)
        {
            var extra = kit.Text(_extra, 11.5, kit.Muted, wrap: true);
            extra.MaxHeight = 72;
            ToolTip.SetTip(extra, _extra);
            input.Children.Add(extra);
        }
        var notice = kit.Text(assistant.Vision?.IsImageEnabled == false ? Of("当前助手未启用图片输入。请配置图像理解助手，或先放入草稿。",
            "Image input is off. Configure Image Understanding or create a draft.") :
            Of("发送时仅将标注后的选区和问题交给图像模型，不附带聊天历史。",
                "Send shares the marked crop and question with your vision model. Chat history stays out of this request."), 11.5, kit.Muted, wrap: true);
        var actions = _send.IsVisible ? Columns("*,*", 8, draft, _send) : Columns("*", 0, draft);
        var content = Col(13, heading, imageLine, kit.Divider(), input, notice, actions);
        Child = kit.Card(Scroll(content), 17, 17, shadow: true);
        Width = 382;
        this.Named("AskPanel");
        Choose(_recipe, false);

        void Choose(Recipe recipe, bool focus = true)
        {
            if (focus && _recipe == Recipe.Custom) _custom = _question.Text ?? string.Empty;
            _recipe = recipe;
            foreach (var (key, button) in _recipes) kit.SetTone(button, key == recipe ? Tone.Accent : Tone.Soft);
            _question.Text = recipe == Recipe.Custom ? _custom : Prompts.Compose(recipe, settings, clip.Width, clip.Height);
            _send.IsEnabled = !string.IsNullOrWhiteSpace(_question.Text);
            if (focus) FocusInput();
        }
    }

    public void FocusInput()
    {
        _question.Focus();
        _question.SelectAll();
    }

    private void CycleTarget()
    {
        _destination = (ChatTarget)(((int)_destination + 1) % 3);
        _target.Content = _kit.Text(Prompts.Target(_destination), 12.5, _kit.Accent, FontWeight.SemiBold).Center();
    }

    public void Confirm() => Submit(!_send.IsVisible);

    private void Submit(bool draft)
    {
        var text = _question.Text?.Trim() ?? "";
        if (!draft && (text.Length == 0 || !_settings.CanSend || _assistant.Id is null)) return;
        if (_extra.Length != 0) text = (text + "\n\n" + _extra).Trim();
        _submit(new Question(text, _destination, draft, _assistant.Id, _assistant.Vision));
    }

    public void Dispose() => _thumbnail?.Dispose();
}
