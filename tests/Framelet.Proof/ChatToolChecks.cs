using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.VisualTree;
using DynamicData;
using Everywhere.Chat;
using Everywhere.Configuration;
using Everywhere.Harness;
using Everywhere.I18N;
using Everywhere.Modding.Testing;
using Everywhere.Views;
using Microsoft.Extensions.DependencyInjection;
using Posyra.Framelet.Core;
using Posyra.Framelet.Platform;
using Posyra.Framelet.Services;
using static Posyra.Framelet.Proof.PickerChecks;

namespace Posyra.Framelet.Proof;

internal static class ChatToolChecks
{
    public static async Task RunAsync(IModTestContext host, string output, Action<bool, string> check)
    {
        // Testing beta.5 supplies the chat template. The desktop application also installs
        // the AvaloniaEdit style required to realize its inner text area and caret.
        var app = Application.Current!;
        app.Styles.Add(new StyleInclude(new Uri("avares://Everywhere.Core/App.axaml"))
        {
            Source = new Uri("avares://Everywhere.Core/Assets/AvaloniaEditStyles.axaml")
        });
        var chat = host.Services.GetRequiredService<ChatWindow>();
        var chats = host.Services.GetRequiredService<IChatContextManager>();
        var state = host.Services.GetRequiredService<PersistentState>();
        var root = chats.CreateChat(true);
        var draft = root.Input.Draft;
        var text = new TextAttachment(new DirectLocaleKey("Note"), "Fixture note");
        draft.Text = "Keep the original draft";
        draft.AttachmentsSource.Add(text);
        var before = ((OfflineVision)host.Services.GetRequiredService<IModelSessionFactory>()).Requests;
        var settings = (SettingsItemsControl)host.Services.GetRequiredService<IModSettingsRegistry>().CreateView(HostChecks.Id)!;
        var controls = settings.ItemsSource!.OfType<SettingsGroupItem>().SelectMany(g => g.Children ?? []).ToArray();
        async Task Set(string name, bool value)
        {
            var item = controls.Single(i => i.HeaderKey is DynamicLocaleKey { Key: string key } && key == "Framelet_" + name);
            item.SetCurrentValue(SettingsItem.ValueProperty, value);
            await SettleAsync(host, chat);
        }
        var opened = new List<Window>();
        using var watch = Window.WindowOpenedEvent.AddClassHandler<Window>((w, _) =>
        {
            if (w.GetType().Assembly.GetName().Name == "Framelet" && !opened.Contains(w)) opened.Add(w);
        }, RoutingStrategies.Direct, true);
        Window? Visible(string type) => opened.LastOrDefault(w => w.GetType().Name == type && w.IsVisible);
        chat.Width = 1170;
        chat.Height = 760;
        chat.Show();
        chat.SizeToContent = SizeToContent.Manual;
        chat.PlatformImpl!.Resize(new Size(1170, 760), WindowResizeReason.User);
        var limit = state.MaxChatAttachmentCount;
        try
        {
            await SettleAsync(host, chat);
            var attachments = chat.FindControl<Button>("AddAttachmentButton")!;
            var flyout = (Flyout)attachments.Flyout!;
            var menu = ((Control)flyout.Content!).GetLogicalDescendants().OfType<ItemsControl>().Single(x => x.Name == "AddAttachmentMenuItemsControl");
            MenuItem[] Items() => menu.Items.OfType<MenuItem>().ToArray();
            var native = Items().Where(item => item.Name?.StartsWith("posyra.") != true).ToArray();
            check(native.Length == 4 && Items().Select(x => x.Name).SequenceEqual(["PickVisualElementMenuItem", "TakeScreenshotMenuItem",
                "posyra.framelet.attach", "posyra.framelet.scroll", "PasteClipboardMenuItem", "AttachFileMenuItem"]),
                "the two Framelet actions follow the official screenshot action and keep all native items in order");
            await Set("ShowChatTools", false);
            check(Items().SequenceEqual(native), "disabling chat integration restores the exact original attachment controls");
            await Set("ShowChatTools", true);
            check(Items().Length == 6, "re-enabling chat tools restores each item once");
            var clipboard = chat.Clipboard!;
            await clipboard.SetTextAsync("preserve the fixture clipboard");
            flyout.ShowAt(attachments);
            await SettleAsync(host, chat);
            var previousLocale = LocaleManager.CurrentLocale;
            try
            {
                foreach (var locale in new[] { LocaleName.ZhHans, LocaleName.En })
                {
                    LocaleManager.CurrentLocale = locale;
                    await SettleAsync(host, chat);
                    var menuItem = Items().Single(i => i.Name == "posyra.framelet.attach");
                    check(menuItem.IsEffectivelyVisible && menuItem.Icon is not null &&
                        menuItem.Header as string == (locale == LocaleName.En ? "Framelet · Capture and attach" : "帧贴 · 截图标注后附加"),
                        $"the packaged attachment menu updates the visible localized action ({locale})");
                    // The separate popup presenter applies its own DPI transform. Render the
                    // content in its original layout with the host's actual menu background.
                    var panel = (DockPanel)flyout.Content!;
                    using var background = panel.SetValue(Panel.BackgroundProperty,
                        ((Avalonia.Controls.Primitives.TemplatedControl)flyout.Popup.Child!).Background,
                        Avalonia.Data.BindingPriority.Animation);
                    Renders.Save(panel, output, locale == LocaleName.En ? "chat-attachments" : "chat-attachments.zh-Hans", 3);
                }
            }
            finally { LocaleManager.CurrentLocale = previousLocale; }
            await SettleAsync(host, chat);
            var attach = Items().Single(i => i.Name == "posyra.framelet.attach");
            attach.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await AppearanceChecks.UntilAsync(host, () => Visible("EditorWindow") is not null);
            var editor = Visible("EditorWindow")!;
            await SettleAsync(host, editor);
            CanvasChecks.Drag(editor, new(150, 120), new(662, 438));
            await SettleAsync(host, editor);
            var attachButton = Find<Button>(editor, "Attach");
            check(!flyout.IsOpen && draft.AttachmentsSource.Count == 1 && attachButton.IsEffectivelyVisible,
                $"a crop opens review without writing an attachment (menu {flyout.IsOpen}, count {draft.AttachmentsSource.Count}, button {attachButton.IsEffectivelyVisible})");
            KeyPress(editor, Key.K);
            CanvasChecks.Drag(editor, new(198, 176), new(364, 253));
            await SettleAsync(host, editor);
            KeyPress(editor, Key.Enter);
            KeyPress(editor, Key.Enter);
            await AppearanceChecks.UntilAsync(host, () => !editor.IsVisible && draft.AttachmentsSource.Count == 2, 6000);
            check(ReferenceEquals(chats.Current, root) && draft.Text == "Keep the original draft" &&
                ReferenceEquals(draft.AttachmentsSource.Items.First(), text) && draft.AttachmentsSource.Items.Last() is FileAttachment { IsImage: true } &&
                !root.Data.HasHistory && ((OfflineVision)host.Services.GetRequiredService<IModelSessionFactory>()).Requests == before &&
                await clipboard.TryGetTextAsync() == "preserve the fixture clipboard",
                "Enter attaches once without clearing text, replacing earlier attachments, sending a turn or writing the clipboard");
            var file = (FileAttachment)draft.AttachmentsSource.Items.Last();
            using var pixels = Pixels.Decode(await File.ReadAllBytesAsync(file.FilePath));
            var padding = FrameStyle.SuggestedPadding(512, 318);
            using var source = PixelChecks.Pattern(1280, 720);
            check(pixels.Width == 512 + 2 * padding && pixels.Height == 318 + 2 * padding &&
                pixels.GetPixel(padding + 90, padding + 80) != source.GetPixel(240, 200) &&
                pixels.GetPixel(padding + 380, padding + 150) == source.GetPixel(530, 270),
                "the actual draft blob contains the selected rectangle, border and solid redaction");
            var destination = DraftDestination.Capture(chats);
            bool Rejected()
            {
                try { destination.Check(chats, state); return false; }
                catch (UserNotice) { return true; }
            }
            state.MaxChatAttachmentCount = 2;
            check(Rejected(), "the current host attachment limit also applies after returning from the editor");
            state.MaxChatAttachmentCount = limit;
            var next = chats.CreateChat(true);
            check(Rejected() && !next.Input.HasContent && draft.AttachmentsSource.Count == 2,
                "a different active session can never inherit the pending image");
            await next.DispatchAsync(() =>
            {
                next.Data.StartTurn(new UserChatMessage("Synthetic request", []));
                var reply = new AssistantChatMessage();
                reply.AddSpan(new AssistantChatMessageTextSpan("A short, completed fixture answer."));
                reply.FinishedAt = DateTimeOffset.UtcNow;
                next.Data.Append(reply);
            });
            Button? Pin() => chat.GetVisualDescendants().OfType<Button>().SingleOrDefault(c => c.Name == "FrameletPinAnswer");
            await AppearanceChecks.UntilAsync(host, () => Pin() is not null);
            await Set("CanPinText", false);
            check(Pin() is null, "the text pin preference removes only the answer action");
            await Set("CanPinText", true);
            await AppearanceChecks.UntilAsync(host, () => Pin() is not null);
            var pin = Pin()!;
            check(pin.Parent is Panel bar && bar.Children.OfType<Button>().Any(b => b.Name == "PART_TurnCopyButton"),
                "pin answer shares the footer with the native copy action");
            pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await AppearanceChecks.UntilAsync(host, () => Visible("PinWindow") is not null);
            check(await clipboard.TryGetTextAsync() == "preserve the fixture clipboard" &&
                ((OfflineVision)host.Services.GetRequiredService<IModelSessionFactory>()).Requests == before,
                "pinning a visible answer performs no model request or clipboard write");
            Renders.Save(chat, output, "chat-tools");
            Visible("PinWindow")?.Close();
            await CheckChatPasteAsync(host, chat, chats, check);
        }
        finally
        {
            state.MaxChatAttachmentCount = limit;
            foreach (var window in opened.Where(w => w.IsVisible).ToArray()) window.Close();
            chat.Hide();
            await host.DrainUIAsync();
        }
    }

    private static async Task CheckChatPasteAsync(IModTestContext host, ChatWindow chat, IChatContextManager chats, Action<bool, string> check)
    {
        var draft = chats.CreateChat(true).Input.Draft;
        await SettleAsync(host, chat);
        chat.Activate();
        var editor = chat.FindControl<ChatInputArea>("ChatInputArea")!.GetVisualDescendants().OfType<ChatTextEditor>().Single();
        editor.Focus();
        await SettleAsync(host, chat);
        var field = chat.FocusManager?.GetFocusedElement() as Control;
        using var destination = field is null ? null : PasteTarget.ForEditor(chat, field, chats);
        check(destination is not null && editor.IsKeyboardFocusWithin, $"the native chat editor resolves the focused child to the host paste route ({field?.GetType().Name}, active {chat.IsActive}, focus {editor.IsKeyboardFocusWithin})");
        if (destination is null) return;
        await using var shelf = new ClipboardShelf(chat.Clipboard!, new FrameletSettings(), host.DataDirectory, () => 1, () => false);
        shelf.Configure();
        var text = await shelf.WriteAsync(Clip.Plain("a synthetic paste"), default);
        var sent = await destination.PasteAsync(() => shelf.IsCurrent(text), ct => shelf.MatchesAsync(text, ct), default);
        await SettleAsync(host, chat);
        check(sent && draft.Text == "a synthetic paste" && !chats.Current.Data.HasHistory,
            "pasting verified text in the actual composer updates the unsent draft once");
        using var pixels = PixelChecks.Pattern(172, 109);
        using var forImage = PasteTarget.ForEditor(chat, field!, chats)!;
        var image = await shelf.WriteAsync(Clip.Picture(pixels), default);
        var attached = await forImage.PasteAsync(() => shelf.IsCurrent(image), ct => shelf.MatchesAsync(image, ct), default);
        for (var i = 0; i < 24 && draft.AttachmentsSource.Count == 0; i++) await SettleAsync(host, chat);
        check(attached && draft.AttachmentsSource.Items.SingleOrDefault() is FileAttachment { IsImage: true } &&
            draft.Text == "a synthetic paste" && !chats.Current.Data.HasHistory,
            "a history image follows native attachment handling without changing text or sending");
        using var stale = PasteTarget.ForEditor(chat, field!, chats)!;
        var next = chats.CreateChat(true);
        await SettleAsync(host, chat);
        editor.Focus();
        check(!await stale.PasteAsync(() => true, _ => Task.FromResult(true), default) && !next.Input.HasContent,
            "reusing the same editor in a different chat invalidates the captured paste target");
    }

}
