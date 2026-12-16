using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using static Posyra.Framelet.Core.Tr;
using static Posyra.Framelet.Ui.Kit;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

internal sealed partial class QuestionPanel
{
    private static string DisplayName(AssistantLabel label)
    {
        var vision = label.Vision;
        return vision is null || vision.Name == label.Name ? label.Name : $"{label.Name} → {vision.Name}";
    }

    private void UpdateAssistant()
    {
        var unavailable = _assistant.Id is null || _assistant.Vision?.IsImageEnabled == false;
        _assistantName.Text = DisplayName(_assistant);
        HintTip.Set(_chooseAssistant, _assistantName.Text);
        _send.IsVisible = _settings.CanSend && !unavailable;
        _actions.ColumnDefinitions = new ColumnDefinitions(_send.IsVisible ? "*,*" : "*,0");
        _actions.ColumnSpacing = _send.IsVisible ? 8 : 0;
        _kit.SetTone(_save, _send.IsVisible ? Tone.Soft : Tone.Solid);
        _policy.Text = unavailable ? Of("请选择支持图片的助手，或先放入聊天草稿。", "Choose an image assistant or save a draft in chat.") :
            !_send.IsVisible ? Of("草稿会在聊天窗口中打开，确认后再发送。", "Review the image and question in chat before sending.") :
            _draft.Destination == ChatTarget.Current
                ? Of("所选助手会收到选区、问题和当前对话的上下文。", "The selected assistant receives this image, question and current chat context.")
                : Of("在新对话中发送选区和问题，不带入其他对话。", "Start a new chat with this selection and question only.");
        _policy.Foreground = unavailable ? _kit.Danger : _kit.Muted;
        _shortcut.Text = _send.IsVisible
            ? Of("Tab 切换模板    Shift+Enter 换行    Enter 发送", "Tab to cycle    Shift+Enter newline    Enter to send")
            : Of("Tab 切换模板    Shift+Enter 换行    Enter 放入草稿", "Tab to cycle    Shift+Enter newline    Enter for draft");
        UpdateInput();
    }

    private void OpenAssistants()
    {
        if (_picker is not null || _disposed || _detail is not null) return;
        _kit.Motion.ClearOutgoing(_stage);
        var list = _initial.Choices?.Invoke() ?? [_initial];
        var k = _kit;
        var search = k.Input(Of("搜索助手或模型", "Search assistants or models")).Named("AssistantSearch");
        var rows = Col(4);
        var results = Scroll(rows);
        var heading = Columns("Auto,*,Auto", 8, k.Icon(Glyph.Sparkles, 18, k.Iris.Ink),
            k.Text(Of("选择提问助手", "Choose an assistant"), 15, k.Ink, FontWeight.SemiBold),
            k.Button(Glyph.X, null, Of("返回提问", "Back to question"), CloseAssistants, height: 29));
        var note = k.Text(Of("只为这张截图切换，不改变聊天窗口的默认助手。",
            "Applies to this image only. Your chat assistant stays the same."), 11.5, k.Muted, wrap: true);
        var card = k.Card(Rows("Auto,Auto,*,Auto", 11, heading, search, results, note), 20, 17, k.Paper, true).Named("AssistantMenu");
        card.MaxWidth = 406;
        card.MaxHeight = 422;
        card.VerticalAlignment = VerticalAlignment.Center;
        results.MinHeight = 52;
        card.Margin = new Thickness(16);
        var layer = new Border { Background = k.Scrim, Child = card };
        _picker = layer;
        _stage.Children.Add(layer);
        _main.IsEnabled = false;
        layer.PointerPressed += (_, e) => { if (e.Source == layer) { e.Handled = true; CloseAssistants(); } };
        var items = new List<(AssistantLabel Label, Button Button)>();
        var selected = 0;
        void Select(int index)
        {
            if (items.Count == 0) return;
            selected = Math.Clamp(index, 0, items.Count - 1);
            for (var i = 0; i < items.Count; i++) k.SetTone(items[i].Button, i == selected ? Tone.Accent : Tone.Plain);
            items[selected].Button.BringIntoView();
        }
        void Pick(AssistantLabel label)
        {
            if (_disposed || _picker is null) return;
            _assistant = label;
            _draft.ChosenAssistant = label.Id;
            UpdateAssistant();
            CloseAssistants();
            k.Motion.Enter(_chooseAssistant, y: 2, scale: .99, duration: 145);
        }
        void Populate()
        {
            var query = search.Text?.Trim() ?? "";
            rows.Children.Clear();
            items.Clear();
            results.Offset = default;
            foreach (var item in list)
            {
                var name = DisplayName(item);
                var model = item.Vision?.ModelId ?? "";
                if (item.Id is null || !name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                    !model.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                var hasVision = item.Vision?.IsImageEnabled != false;
                var state = hasVision ? Of("图片", "Vision") : Of("仅草稿", "Draft only");
                var extra = model.Length == 0 ? state : $"{state}  ·  {model}";
                var identity = Col(3, k.Text(name, 13, k.Ink, FontWeight.SemiBold), k.Text(extra, 11.5, k.Muted));
                var selectedItem = item.Id == _assistant.Id;
                var row = Columns("Auto,*,Auto", 10, k.Icon(hasVision ? Glyph.Photo : Glyph.Message, 18, hasVision ? k.Accent : k.Muted),
                    identity, selectedItem ? k.Icon(Glyph.Check, 17, k.Accent) : new Panel { Width = 17 });
                var button = k.Surface(row, name + " " + extra, () => Pick(item)).Named("AssistantChoice." + items.Count);
                button.Padding = new Thickness(10, 8);
                button.Focusable = false;
                HintTip.Set(button, name + "\n" + extra);
                items.Add((item, button));
                rows.Children.Add(button);
            }
            if (items.Count == 0)
                rows.Children.Add(k.Text(Of("未找到助手。可在 Everywhere 的助手页添加。",
                    "No matches. Add an assistant in Everywhere."), 13, k.Muted, wrap: true).Margin(8, 12));
            else Select(items.FindIndex(x => x.Label.Id == _assistant.Id));
        }
        search.TextChanged += (_, _) => Populate();
        layer.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Handled || IsComposing(search) || items.Count == 0) return;
            switch (e.Key)
            {
                case Key.Up: Select(selected - 1); break;
                case Key.Down: Select(selected + 1); break;
                case Key.Enter: Pick(items[selected].Label); break;
                default: return;
            }
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        Populate();
        k.Motion.Enter(layer, y: 0, duration: 116);
        k.Motion.Enter(card, y: 6, scale: .975, duration: 185);
        search.Focus();
    }

    private void CloseAssistants()
    {
        if (_picker is null) return;
        _kit.Motion.Retire(_stage, _picker, scrim: true);
        _picker = null;
        _main.IsEnabled = true;
        FocusInput(selectAll: false);
    }
}
