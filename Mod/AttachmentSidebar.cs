using System.Reactive.Disposables;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Everywhere.I18N;
using Everywhere.Mods.Api;
using Everywhere.Views;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using Tabler.Avalonia;
using LocaleKey = Posyra.Framelet.I18N.LocaleKey;

namespace Posyra.Framelet;

/// <summary>One lazy tab on the native + page. Opening the page never captures pixels,
/// enumerates clipboard entries or snapshots a particular conversation.</summary>
internal static class AttachmentSidebar
{
    internal const string TabId = "posyra.framelet.tab.attach";

    public static IDisposable Register(IChatApi chat, FrameletSession session)
    {
        var title = new DynamicLocaleKey(LocaleKey.Framelet_Title);
        return chat.RightSidebar.RegisterTabTemplate(new ChatRightSidebarTabTemplate(TabId, title,
            () => new ChatRightSidebarTabDescriptor(TabId, title, surface => CreateView(chat, session, surface),
                IconFactory: _ => Brand.Mark(16), Order: 120),
            IconFactory: _ => Brand.Mark(22), Order: 120));
    }

    private static ChatSurfaceViewLease CreateView(IChatApi chat, FrameletSession session, ChatSurfaceContext surface)
    {
        var leases = new CompositeDisposable();
        try
        {
            var heading = Label(LocaleKey.Framelet_SidebarHeading, 18, FontWeight.SemiBold);
            heading.VerticalAlignment = VerticalAlignment.Center;
            var header = Kit.Columns("*,Auto", 8, heading, Brand.Illustration("Capture", 68));
            var capture = ActionButton("Capture", LocaleKey.Framelet_SidebarCapture, LocaleKey.Framelet_SidebarCaptureHint,
                TablerIconKind.Screenshot, () => session.CaptureAttachment(false));
            var scroll = ActionButton("Scroll", LocaleKey.Framelet_SidebarScroll, LocaleKey.Framelet_SidebarScrollHint,
                TablerIconKind.ArrowsVertical, () => session.CaptureAttachment(true));
            var history = ActionButton("History", LocaleKey.Framelet_SidebarHistory, LocaleKey.Framelet_SidebarHistoryHint,
                TablerIconKind.ClipboardText, session.AttachHistory);
            var privacy = Kit.Columns("Auto,*", 7, new TablerIcon { Kind = TablerIconKind.Lock, Size = 15,
                VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) },
                Label(LocaleKey.Framelet_SidebarPrivacy, 12, muted: true));
            privacy.Margin = new Thickness(3, 4, 3, 0);
            var column = Kit.Col(12, header, Kit.Col(8, capture, scroll, history), privacy);
            column.Margin = new Thickness(16, 18, 16, 20);
            var view = Kit.Scroll(column);
            view.Name = "FrameletSidebar";
            void Refresh()
            {
                history.IsVisible = session.CanAttachHistory;
                capture.IsEnabled = scroll.IsEnabled = history.IsEnabled = !session.IsCapturing;
            }
            Refresh();
            session.Changed += Refresh;
            leases.Add(Disposable.Create(() => session.Changed -= Refresh));
            return new(view, leases);
        }
        catch
        {
            leases.Dispose();
            throw;
        }

        TextBlock Label(string key, double size, FontWeight weight = FontWeight.Normal, bool muted = false)
        {
            var label = new TextBlock { FontSize = size, FontWeight = weight, TextWrapping = TextWrapping.Wrap };
            if (muted) label[!TextBlock.ForegroundProperty] = new DynamicResourceExtension("MutedColor");
            leases.Add(label.Bind(TextBlock.TextProperty, new DynamicLocaleKey(key)));
            return label;
        }

        Button ActionButton(string name, string title, string description, TablerIconKind kind, Action run)
        {
            var glyph = new TablerIcon { Kind = kind, Size = 19, VerticalAlignment = VerticalAlignment.Center };
            glyph[!TablerIcon.ForegroundProperty] = new DynamicResourceExtension("ForegroundColor");
            var badge = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(10),
                VerticalAlignment = VerticalAlignment.Center, Child = glyph };
            badge[!Border.BackgroundProperty] = new DynamicResourceExtension("PrimaryColor10");
            var copy = Kit.Col(3, Label(title, 14, FontWeight.Medium), Label(description, 12, muted: true));
            var button = new Button
            {
                Name = "FrameletSidebar" + name, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(11, 12),
                CornerRadius = new CornerRadius(12), Content = Kit.Columns("Auto,*,Auto", 10, badge, copy,
                    new TablerIcon { Kind = TablerIconKind.ChevronRight, Size = 15, VerticalAlignment = VerticalAlignment.Center })
            };
            button.Classes.Add("Outline");
            leases.Add(button.Bind(AutomationProperties.NameProperty, new DynamicLocaleKey(title)));
            leases.Add(button.Bind(AutomationProperties.HelpTextProperty, new DynamicLocaleKey(description)));
            void Click(object? sender, RoutedEventArgs args)
            {
                if (leases.IsDisposed || !session.Settings.ShowChatTools || !button.IsEffectivelyVisible || session.IsCapturing ||
                    !chat.RightSidebar.IsOpened || chat.RightSidebar.ActiveTabId != TabId ||
                    chat.Window.ActiveWindow is not { } window || window != surface.Window) return;
                // Return focus before the transient window takes over. A compact overlay covers
                // the composer; inline tabs can stay open for attaching several items in a row.
                if (chat.Window.Morphology == ChatWindowMorphology.Compact) chat.Window.SetRightSidebarOpened(false);
                window.FindControl<ChatInputArea>("ChatInputArea")?.Focus();
                run();
            }
            button.Click += Click;
            leases.Add(Disposable.Create(() => button.Click -= Click));
            return button;
        }
    }
}
