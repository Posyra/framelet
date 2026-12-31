using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Everywhere.AI;
using Everywhere.Chat;
using Everywhere.Configuration;
using Everywhere.Harness;
using Everywhere.I18N;
using Everywhere.Modding.Testing;
using Everywhere.Views;
using Microsoft.Extensions.DependencyInjection;
using static Posyra.Framelet.Proof.PickerChecks;

namespace Posyra.Framelet.Proof;

/// <summary>Exercise the compiled ZIP exclusively through the host window and its native templates.</summary>
internal static class AttachmentSidebarChecks
{
    public static async Task RunAsync(IModTestContext host, ChatWindow chat, IChatContextManager chats, Func<string, bool, Task> set,
        Func<string, Window?> visible, string output, Action<bool, string> check)
    {
        var sidebar = chat.RightSidebar;
        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        var previousLocale = LocaleManager.CurrentLocale;
        var previousSize = chat.ClientSize;
        var transport = (OfflineVision)host.Services.GetRequiredService<IModelSessionFactory>();
        var requests = transport.Requests;
        var models = host.Services.GetRequiredService<Settings>().Model;
        var original = models.SelectedCustomAssistant;
        var fixture = new CustomAssistant { Name = "Studio Vision", Configuration = new AdvancedAssistantConfiguration
            { InputModalities = Modalities.Text | Modalities.Image, ModelId = "studio-vision-fixture" } };
        var root = chats.CreateChat(true);
        var draft = root.Input.Draft;
        await chat.Clipboard!.SetTextAsync("Fixture clipboard");
        var title = chat.FindControl<Button>("RightSidebarNewTabButton")!;
        var editor = chat.FindControl<ChatInputArea>("ChatInputArea")!.TextEditor!;
        var content = chat.FindControl<Border>("RightSidebarContentHost")!;
        const string tab = AttachmentSidebar.TabId;
        Button Action(string name) => content.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "FrameletSidebar" + name);
        Button? Launcher() => content.GetVisualDescendants().OfType<Button>()
            .SingleOrDefault(b => b.DataContext is ChatRightSidebarTemplate { Id: tab });
        void Resize(Size size)
        {
            chat.Width = size.Width;
            chat.Height = size.Height;
            chat.PlatformImpl!.Resize(size, WindowResizeReason.User);
        }
        async Task SettleDrawerAsync()
        {
            await SettleAsync(host, chat);
            await Task.Delay(250);
            await SettleAsync(host, chat);
        }
        try
        {
            models.CustomAssistants.Add(fixture);
            models.SelectedCustomAssistant = fixture;
            LocaleManager.CurrentLocale = LocaleName.ZhHans;
            app.RequestedThemeVariant = ThemeVariant.Light;
            Resize(new(1170, 660));
            chat.Activate();
            await SettleAsync(host, chat);
            check(!sidebar.Tabs.Any(t => t.Id == tab) && !sidebar.IsOpened,
                "a sidebar template does not force open the drawer or pre-create a tab");
            sidebar.IsOpened = true;
            await SettleDrawerAsync();
            check(Launcher() is { IsEffectivelyVisible: true } && sidebar.ActiveTabId == "everywhere.tab.new",
                "the native new-tab page exposes a single Framelet launcher");
            Renders.Save(chat, output, "sidebar-start.zh-Hans");
            Click(chat, Launcher()!);
            await SettleDrawerAsync();
            check(content.Child is ScrollViewer { Name: "FrameletSidebar" } && sidebar.ActiveTabId == tab &&
                !sidebar.Tabs.Any(t => t.Id == "everywhere.tab.new") && visible("ClipboardPicker") is null &&
                visible("EditorWindow") is null && !root.Input.HasContent && !root.Data.HasHistory &&
                !content.GetVisualDescendants().OfType<TextBlock>().Any(item => item.Text?.Contains("Harbor blue") == true ||
                    item.Text?.Contains("#146C94") == true || item.Text?.Contains("Fixture clipboard") == true),
                "opening the tab discloses no clipboard entries and never starts a capture, picker or message");
            foreach (var (locale, caption, suffix, theme) in new[]
                { (LocaleName.ZhHans, "剪贴板历史", ".zh-Hans", ThemeVariant.Light), (LocaleName.En, "Clipboard history", "", ThemeVariant.Dark) })
            {
                LocaleManager.CurrentLocale = locale;
                app.RequestedThemeVariant = theme;
                draft.Text = locale == LocaleName.En ? "Use this color for a seaside travel poster." : "帮我用这个颜色设计一张海边旅行海报。";
                await SettleDrawerAsync();
                var history = Action("History");
                check(history.IsEffectivelyVisible && AutomationProperties.GetName(history) == caption &&
                    history.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == caption) &&
                    content.ActualThemeVariant == theme && new[] { "Capture", "Scroll", "History" }.Select(Action)
                        .All(button => button is { IsEffectivelyVisible: true, Focusable: true } && button.Bounds.Height >= 52),
                    $"the live sidebar follows {locale} and {theme} with accessible capture, scroll and history buttons");
                Renders.Save(chat, output, "sidebar-attachments" + suffix);
            }
            var old = Action("History");
            Click(chat, title);
            await SettleAsync(host, chat);
            old.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(Launcher() is not null && visible("ClipboardPicker") is null,
                "switching tabs retires the hidden view and releases its actions");
            Renders.Save(chat, output, "sidebar-start");
            Click(chat, Launcher()!);
            await SettleDrawerAsync();
            check(sidebar.Tabs.Count(t => t.Id == tab) == 1 && sidebar.ActiveTabId == tab && Action("History") != old,
                "a second launch reuses one tab with a fresh view and no duplicate handler");
            await set("IsClipboardEnabled", false);
            check(!Action("History").IsVisible && Action("Scroll").IsEffectivelyVisible && Action("Capture").IsEffectivelyVisible,
                "turning history off removes only that sidebar action");
            await set("IsClipboardEnabled", true);
            chat.Activate();
            await SettleAsync(host, chat);
            var field = editor.GetVisualDescendants().OfType<AvaloniaEdit.TextEditor>().Single();
            editor.Focus();
            field.Select(4, 10);
            Click(chat, Action("History"));
            await AppearanceChecks.UntilAsync(host, () => visible("ClipboardPicker") is not null);
            var picker = visible("ClipboardPicker")!;
            await SettleAsync(host, picker);
            check(picker.Owner == chat && sidebar.IsOpened && Find<StackPanel>(picker, "AttachMode").IsEffectivelyVisible,
                "the inline sidebar opens a chat-owned attachment picker");
            Click(picker, Find<Button>(picker, "HistoryFilter.Color"));
            await AppearanceChecks.UntilAsync(host, () => picker.GetVisualDescendants().OfType<Button>()
                .Any(button => AutomationProperties.GetAutomationId(button) == "Framelet.HistoryRow.0"));
            KeyPress(picker, Key.Enter);
            await AppearanceChecks.UntilAsync(host, () => draft.Attachments.Count == 1);
            await SettleAsync(host, chat);
            check(draft.Attachments is [ModAttachment { FallbackPrompt: "#146C94" }] && !root.Data.HasHistory &&
                draft.Text == "Use this color for a seaside travel poster." && await chat.Clipboard!.TryGetTextAsync() == "Fixture clipboard" &&
                transport.Requests == requests, "history selection attaches once to the original draft without changing text or clipboard");
            check(editor.IsKeyboardFocusWithin && field.SelectionStart == 4 && field.SelectionLength == 10,
                $"history selection restores composer focus and selection (active {chat.IsActive}, focus {chat.FocusManager?.GetFocusedElement()?.GetType().Name}, selection {field.SelectionStart} + {field.SelectionLength})");
            Click(chat, Action("History"));
            await AppearanceChecks.UntilAsync(host, () => visible("ClipboardPicker") is not null);
            var canceled = visible("ClipboardPicker")!;
            await SettleAsync(host, canceled);
            KeyPress(canceled, Key.Escape);
            await AppearanceChecks.UntilAsync(host, () => !canceled.IsVisible);
            await SettleAsync(host, chat);
            check(editor.IsKeyboardFocusWithin && field.SelectionStart == 4 && field.SelectionLength == 10 &&
                draft.Attachments.Count == 1 && await chat.Clipboard!.TryGetTextAsync() == "Fixture clipboard",
                "Escape from the sidebar picker restores the same draft selection without adding or copying");
            chat.Activate();
            draft.Text = "帮我用这个颜色设计一张海边旅行海报。";
            Resize(new(400, 520));
            LocaleManager.CurrentLocale = LocaleName.ZhHans;
            app.RequestedThemeVariant = ThemeVariant.Light;
            await SettleDrawerAsync();
            check(chat.Morphology == ChatWindowMorphology.Compact && content.Child is ScrollViewer narrow &&
                narrow.Extent.Width <= narrow.Viewport.Width + 1 && Action("Scroll").IsEffectivelyVisible,
                "the compact native drawer wraps labels without any horizontal overflow");
            Renders.Save(chat, output, "sidebar-compact.zh-Hans", 2);
            Click(chat, Action("History"));
            await AppearanceChecks.UntilAsync(host, () => visible("ClipboardPicker") is not null);
            var stale = visible("ClipboardPicker")!;
            await SettleAsync(host, stale);
            var next = chats.CreateChat(true);
            KeyPress(stale, Key.Enter);
            await AppearanceChecks.UntilAsync(host, () => visible("ClipboardPicker") is null);
            await SettleDrawerAsync();
            check(!sidebar.IsOpened && !next.Input.HasContent && draft.Attachments.Count == 1 && transport.Requests == requests,
                "a compact handoff uncovers the composer and rejects later selections after navigating away");
            chat.Activate();
            sidebar.IsOpened = true;
            await SettleDrawerAsync();
            Click(chat, Action("Capture"));
            await AppearanceChecks.UntilAsync(host, () => visible("EditorWindow") is not null);
            var review = visible("EditorWindow")!;
            await SettleAsync(host, review);
            CanvasChecks.Drag(review, new(120, 100), new(700, 450));
            await SettleAsync(host, review);
            check(!sidebar.IsOpened && !next.Input.HasContent && Find<Button>(review, "Attach").IsEffectivelyVisible,
                "sidebar capture opens the real editor for review without attaching or sending automatically");
            KeyPress(review, Key.Enter);
            await AppearanceChecks.UntilAsync(host, () => !review.IsVisible && next.Input.Draft.Attachments.Count == 1);
            check(next.Input.Draft.Attachments is [FileAttachment { IsImage: true }] && !next.Data.HasHistory &&
                transport.Requests == requests && await chat.Clipboard!.TryGetTextAsync() == "Fixture clipboard",
                "explicit confirmation attaches the selected PNG without sending or touching the clipboard");
            sidebar.IsOpened = true;
            await SettleDrawerAsync();
            check(sidebar.CloseTab(tab) && !sidebar.Tabs.Any(t => t.Id == tab), "closing the singleton drops its realized view");
            sidebar.IsOpened = true;
            await SettleDrawerAsync();
            Click(chat, Launcher()!);
            await SettleAsync(host, chat);
            var retired = Action("History");
            await set("ShowChatTools", false);
            retired.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(!sidebar.Tabs.Any(t => t.Id == tab) && visible("ClipboardPicker") is null,
                "disabling chat tools removes the live tab and invalidates its buttons");
            await set("ShowChatTools", true);
        }
        finally
        {
            sidebar.CloseTab(tab);
            sidebar.IsOpened = false;
            models.SelectedCustomAssistant = original;
            models.CustomAssistants.Remove(fixture);
            LocaleManager.CurrentLocale = previousLocale;
            app.RequestedThemeVariant = previousTheme;
            Resize(previousSize);
            await SettleDrawerAsync();
        }
    }
}
