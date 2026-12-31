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
    public const string SelectedText = "Harbor blue · 港湾蓝\r\nCoast & sky · 海岸与天空";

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
            var hasStarters = chat.FindControl<Control>("ChatEmptyStateView") is not null;
            int Starts(string name) => chat.GetVisualDescendants().OfType<Button>().Count(b => b.Name == "FrameletStart" + name);
            check(Starts("Capture") == (hasStarters ? 1 : 0) && Starts("History") == (hasStarters ? 1 : 0),
                $"the API exposes starter actions only on a host with an empty-state footer ({hasStarters})");
            var attachments = chat.FindControl<Button>("AddAttachmentButton")!;
            var flyout = (Flyout)attachments.Flyout!;
            var menu = ((Control)flyout.Content!).GetLogicalDescendants().OfType<ItemsControl>().Single(x => x.Name == "AddAttachmentMenuItemsControl");
            MenuItem[] Items() => menu.Items.OfType<MenuItem>().ToArray();
            var native = Items().Where(item => item.Name?.StartsWith("posyra.") != true).ToArray();
            check(native.Length == 4 && Items().Select(x => x.Name).SequenceEqual(["PickVisualElementMenuItem", "TakeScreenshotMenuItem",
                "posyra.framelet.attach", "posyra.framelet.scroll", "PasteClipboardMenuItem", "posyra.framelet.history", "AttachFileMenuItem"]),
                "history and capture actions follow the corresponding native menu items without reordering them");
            await Set("ShowChatTools", false);
            check(Items().SequenceEqual(native) && Starts("Capture") == 0 && Starts("History") == 0,
                "disabling chat integration restores the exact original attachment controls and empty state");
            await Set("ShowChatTools", true);
            check(Items().Length == 7, "re-enabling chat tools restores each item once");
            await Set("IsClipboardEnabled", false);
            check(Items().Length == 6 && !Items().Any(i => i.Name == "posyra.framelet.history") && Starts("History") == 0 &&
                Starts("Capture") == (hasStarters ? 1 : 0),
                "disabling history leaves both screenshot actions intact");
            await Set("IsClipboardEnabled", true);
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
            var language = LocaleManager.CurrentLocale;
            try
            {
                foreach (var locale in new[] { LocaleName.ZhHans, LocaleName.En })
                {
                    LocaleManager.CurrentLocale = locale;
                    await CheckHistoryAsync(host, chat, chats, () => Items().Single(i => i.Name == "posyra.framelet.history"),
                        () => Visible("ClipboardPicker"), output, check);
                }
            }
            finally { LocaleManager.CurrentLocale = language; }
            await CheckChatPasteAsync(host, chat, chats, check);
            await CheckBranchDestinationsAsync(host, chat, chats, check);
            await AttachmentSidebarChecks.RunAsync(host, chat, chats, Set, Visible, output, check);
        }
        finally
        {
            state.MaxChatAttachmentCount = limit;
            foreach (var window in opened.Where(w => w.IsVisible).ToArray()) window.Close();
            chat.Hide();
            await host.DrainUIAsync();
        }
    }

    private static async Task CheckHistoryAsync(IModTestContext host, ChatWindow chat, IChatContextManager chats, Func<MenuItem> action,
        Func<Window?> currentPicker, string output, Action<bool, string> check)
    {
        var requests = (OfflineVision)host.Services.GetRequiredService<IModelSessionFactory>();
        var before = requests.Requests;
        var root = chats.CreateChat(true);
        var draft = root.Input.Draft;
        var suffix = Tr.IsChinese ? ".zh-Hans" : "";
        var question = Tr.Of("帮我用这个颜色设计一张海边旅行海报。", "Use this color for a seaside travel poster.");
        draft.Text = question;
        await chat.Clipboard!.SetTextAsync("untouched fixture");
        async Task<Window> Open(string category)
        {
            action().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await AppearanceChecks.UntilAsync(host, () => currentPicker() is not null);
            var picker = currentPicker()!;
            await SettleAsync(host, picker);
            Click(picker, Find<Button>(picker, "HistoryFilter." + category));
            await AppearanceChecks.UntilAsync(host, () => picker.GetVisualDescendants().OfType<Button>()
                .Any(button => AutomationProperties.GetAutomationId(button) == "Framelet.HistoryRow.0"));
            await SettleAsync(host, picker);
            return picker;
        }
        var text = await Open("Text");
        check(Find<StackPanel>(text, "AttachMode").IsEffectivelyVisible && !text.GetVisualDescendants().OfType<Button>()
            .Any(b => AutomationProperties.GetAutomationId(b) is "Framelet.PinMode" or "Framelet.PasteMode"),
            "attach-only mode is distinct from pinning and pasting");
        Renders.Save(Find<Border>(text, "ClipboardChooser"), output, "attach-history" + suffix, 2);
        KeyPress(text, Key.Enter, KeyModifiers.Shift);
        await AppearanceChecks.UntilAsync(host, () => draft.Attachments.Count == 1);
        var snapshot = (ModAttachment)draft.Attachments[0];
        check(snapshot is { TypeId: "posyra.framelet:clipboard", PayloadJson: "{}", FallbackPrompt: SelectedText, IsEphemeralInDraft: false } &&
            snapshot.DeduplicationKey == Clip.Plain(SelectedText).Id, "the host persists the exact chosen text once, without a second copy in JSON");
        var registry = host.Services.GetRequiredService<IModAttachmentRegistry>();
        var content = new List<Microsoft.Extensions.AI.AIContent>();
        if (registry.TryGetHandler(snapshot.TypeId, out var handler)) handler.BuildModelContent(snapshot, content);
        check(content is [Microsoft.Extensions.AI.TextContent body] && body.Text.Contains(SelectedText),
            "the model projection uses the saved text, not the current clipboard");
        var duplicate = await Open("Text");
        KeyPress(duplicate, Key.Enter);
        await AppearanceChecks.UntilAsync(host, () => currentPicker() is null);
        await SettleAsync(host, chat);
        check(draft.Attachments.Count == 1, "a repeated choice never duplicates a mod attachment");
        var swatch = await Open("Color");
        Click(swatch, Find<Button>(swatch, "HistoryRow.0"));
        await AppearanceChecks.UntilAsync(host, () => draft.Attachments.Count == 2);
        var image = await Open("Image");
        KeyPress(image, Key.Enter);
        await AppearanceChecks.UntilAsync(host, () => draft.Attachments.Count == 3);
        await SettleAsync(host, chat);
        check(draft.Attachments is [ModAttachment, ModAttachment { FallbackPrompt: "#146C94" }, FileAttachment { IsImage: true }] &&
            chat.GetVisualDescendants().OfType<ModAttachmentContentHost>().Count(c => c.Child != c.FallbackContent) == 2,
            "a saved color gets its swatch and a saved image keeps native preview and file handling");
        Renders.Save(chat, output, "chat-history-attachments" + suffix);
        var stale = await Open("Color");
        var next = chats.CreateChat(true);
        KeyPress(stale, Key.Enter);
        await AppearanceChecks.UntilAsync(host, () => currentPicker() is null);
        await SettleAsync(host, chat);
        check(!next.Input.HasContent && draft.Attachments.Count == 3 && draft.Text == question && !root.Data.HasHistory &&
            requests.Requests == before && await chat.Clipboard!.TryGetTextAsync() == "untouched fixture",
            "a stale picker cannot target another chat, overwrite text, write the clipboard or send a request");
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
        var sent = await destination.PasteAsync(() => shelf.IsCurrent(text), ct => shelf.MatchesAsync(text, ct), default,
            item: text.Item, services: host.Services);
        await SettleAsync(host, chat);
        check(sent && draft.Text == "a synthetic paste" && !chats.Current.Data.HasHistory,
            "pasting verified text in the actual composer updates the unsent draft once");
        var input = editor.GetVisualDescendants().OfType<AvaloniaEdit.TextEditor>().Single();
        input.Select(2, 9);
        using var selection = PasteTarget.ForEditor(chat, field!, chats)!;
        var literal = await shelf.WriteAsync(Clip.Plain("  海🌊\r\n\uFFFCcoast  "), default);
        check(await selection.PasteAsync(() => shelf.IsCurrent(literal), ct => shelf.MatchesAsync(literal, ct), default,
            item: literal.Item, services: host.Services) && draft.Text == "a   海🌊\r\ncoast   paste" && editor.IsKeyboardFocusWithin,
            "a literal paste preserves whitespace, emoji and line breaks without injecting object markers");
        input.Undo();
        check(draft.Text == "a synthetic paste", "one native undo restores the entire replaced range");
        input.Select(2, 9);
        using var tooLong = PasteTarget.ForEditor(chat, field!, chats)!;
        var large = await shelf.WriteAsync(Clip.Plain(new string('a', 100_001)), default);
        try
        {
            await tooLong.PasteAsync(() => shelf.IsCurrent(large), ct => shelf.MatchesAsync(large, ct), default,
                item: large.Item, services: host.Services);
            check(false, "an oversized paste must report the limit");
        }
        catch (UserNotice)
        {
            check(draft.Text == "a synthetic paste" && input.SelectionStart == 2 && input.SelectionLength == 9,
                "an oversized text paste reports the limit without truncating the draft or consuming the selection");
        }
        using (editor.BeginComposition())
            check(PasteTarget.ForEditor(chat, field!, chats) is null, "an exclusive input owner cannot lose its selection to history");
        using var pixels = PixelChecks.Pattern(172, 109);
        using var forImage = PasteTarget.ForEditor(chat, field!, chats)!;
        var image = await shelf.WriteAsync(Clip.Picture(pixels), default);
        var attached = await forImage.PasteAsync(() => shelf.IsCurrent(image), ct => shelf.MatchesAsync(image, ct), default,
            item: image.Item, services: host.Services);
        check(attached && draft.AttachmentsSource.Items.SingleOrDefault() is FileAttachment { IsImage: true } &&
            draft.Text == "a synthetic paste" && !chats.Current.Data.HasHistory,
            "a history image only reports success after the native file lands in the unsent draft");
        var original = draft.AttachmentsSource.Items.SingleOrDefault();
        using var repeated = PasteTarget.ForEditor(chat, field!, chats)!;
        try
        {
            await repeated.PasteAsync(() => shelf.IsCurrent(image), ct => shelf.MatchesAsync(image, ct), default,
                item: image.Item, services: host.Services);
            check(false, "duplicate image needs a visible notice");
        }
        catch (UserNotice) { check(draft.AttachmentsSource.Count == 1, "pasting the same image twice reports the duplicate"); }
        var state = host.Services.GetRequiredService<PersistentState>();
        var maximum = state.MaxChatAttachmentCount;
        using var otherPixels = PixelChecks.Pattern(190, 120);
        var nextImage = await shelf.WriteAsync(Clip.Picture(otherPixels), default);
        using var full = PasteTarget.ForEditor(chat, field!, chats)!;
        try
        {
            state.MaxChatAttachmentCount = 1;
            await full.PasteAsync(() => shelf.IsCurrent(nextImage), ct => shelf.MatchesAsync(nextImage, ct), default,
                item: nextImage.Item, services: host.Services);
            check(false, "a full composer must not silently accept or discard a history image");
        }
        catch (UserNotice error)
        {
            check((error.Message.Contains("已满") || error.Message.Contains("full")) && original is not null &&
                ReferenceEquals(draft.AttachmentsSource.Items.SingleOrDefault(), original) && await shelf.MatchesAsync(nextImage, default),
                "a full draft reports the attachment limit, keeps the original file and leaves the new image copied");
        }
        finally { state.MaxChatAttachmentCount = maximum; }
        using var late = PasteTarget.ForEditor(chat, field!, chats)!;
        var reads = 0;
        try
        {
            await late.PasteAsync(() => shelf.IsCurrent(nextImage), async ct =>
            {
                if (++reads == 2) input.Select(4, 0);
                return await shelf.MatchesAsync(nextImage, ct);
            }, default, item: nextImage.Item, services: host.Services);
            check(false, "the late caret move must stop the image append");
        }
        catch (UserNotice)
        {
            check(reads == 2 && input.SelectionStart == 4 && input.SelectionLength == 0 && draft.AttachmentsSource.Count == 1,
                "a caret change during asynchronous blob storage prevents the final append");
        }
        using var swapped = PasteTarget.ForEditor(chat, field!, chats)!;
        reads = 0;
        try
        {
            await swapped.PasteAsync(() => shelf.IsCurrent(nextImage), async ct =>
            {
                if (++reads == 2) await shelf.WriteAsync(Clip.Plain("more recent"), ct);
                return await shelf.MatchesAsync(nextImage, ct);
            }, default, item: nextImage.Item, services: host.Services);
            check(false, "a newer clipboard write must cancel the pending image paste");
        }
        catch (UserNotice)
        {
            check(reads == 2 && draft.AttachmentsSource.Count == 1 && await chat.Clipboard!.TryGetTextAsync() == "more recent",
                "content replaced during storage is never overwritten or added as the selected image");
        }
        using var stale = PasteTarget.ForEditor(chat, field!, chats)!;
        var next = chats.CreateChat(true);
        await SettleAsync(host, chat);
        editor.Focus();
        check(!await stale.PasteAsync(() => true, _ => Task.FromResult(true), default) && !next.Input.HasContent,
            "reusing the same editor in a different chat invalidates the captured paste target");
    }

    private static async Task CheckBranchDestinationsAsync(IModTestContext host, ChatWindow chat, IChatContextManager chats,
        Action<bool, string> check)
    {
        var root = chats.CreateChat(true);
        var user = await root.DispatchAsync(() => root.Data.StartTurn(new UserChatMessage("Initial request", [])));
        var destination = DraftDestination.Capture(chats);
        var reply = await root.DispatchAsync(() => root.Data.Append(new AssistantChatMessage()));
        check(destination.IsCurrent(chats), "continuing the same turn while picking an attachment preserves the draft target");
        root.Input.BeginEdit(user);
        var edit = DraftDestination.Capture(chats);
        check(!destination.IsCurrent(chats) && edit.IsCurrent(chats), "an active message edit has an independent attachment destination");
        root.Input.EndEdit();
        check(!edit.IsCurrent(chats) && destination.IsCurrent(chats), "an abandoned edit cannot receive a late picker selection");
        root.Input.Draft.Text = "Keep this draft";
        await SettleAsync(host, chat);
        chat.Activate();
        var editor = chat.FindControl<ChatInputArea>("ChatInputArea")!.TextEditor!;
        editor.Focus();
        await SettleAsync(host, chat);
        var bound = DraftDestination.Capture(chats);
        using var paste = PasteTarget.ForEditor(chat, editor, chats)!;
        await root.DispatchAsync(() => root.Data.CreateBranchOn(reply, new AssistantChatMessage()));
        await SettleAsync(host, chat);
        var checkedClipboard = false;
        check(!bound.IsCurrent(chats) && !await paste.PasteAsync(() => true, _ => Task.FromResult(checkedClipboard = true), default) &&
            !checkedClipboard && root.Input.Draft.Text == "Keep this draft",
            "switching the answer branch in the same chat invalidates both pending paste and attachment before accessing clipboard content");
        var current = DraftDestination.Capture(chats);
        using var pixels = PixelChecks.Pattern(128, 96);
        var checks = 0;
        var adding = current.AppendAsync(host.Services, Clip.Picture(pixels), 1024, default, () => ++checks < 2);
        try { await adding; check(false, "late attachment after revocation"); }
        catch (UserNotice) { check(checks == 2 && root.Input.Draft.AttachmentsSource.Count == 0, "revoking access during image storage prevents the final append"); }
        await root.DispatchAsync(() => root.Data.StartTurn(new UserChatMessage("New turn", [])));
        check(!current.IsCurrent(chats), "starting another turn invalidates an earlier attachment picker even if the composer instance is reused");
    }

}
