using System.ComponentModel;
using System.Reactive.Disposables;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using Everywhere.I18N;
using Everywhere.Mods.Api;
using Everywhere.Views;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using Tabler.Avalonia;
using LocaleKey = Posyra.Framelet.I18N.LocaleKey;

namespace Posyra.Framelet;

/// <summary>Reversible actions shared by Compact and Expanded chat, including the native extensions drawer.</summary>
internal sealed class ChatTools(IChatApi chat, FrameletSession session) : IDisposable
{
    private readonly List<IDisposable> _actions = [];
    private IDisposable? _pin;
    private IDisposable? _history, _starters;
    private (bool History, bool Capsule)? _starterOptions;
    private bool _disposed;

    public void Start()
    {
        session.Settings.PropertyChanged += Changed;
        Configure();
    }

    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(FrameletSettings.ShowChatTools) or nameof(FrameletSettings.CanPinText) or
            nameof(FrameletSettings.AllowCompanionPins) or nameof(FrameletSettings.IsClipboardEnabled) or
            nameof(FrameletSettings.AllowChatletActions))) return;
        if (Dispatcher.UIThread.CheckAccess()) Configure();
        else Dispatcher.UIThread.Post(Configure);
    }

    private void Configure()
    {
        if (_disposed) return;
        var settings = session.Settings;
        if (!settings.ShowChatTools) { Remove(); return; }
        if (_actions.Count == 0)
        {
            var title = new DynamicLocaleKey(LocaleKey.Framelet_ChatAsk);
            _actions.Add(chat.UI.Contribute(ChatSlotIds.TitleBarExtensions, new ChatActionContribution
            {
                Id = "posyra.framelet.ask",
                TitleKey = title,
                IconFactory = _ => Brand.Mark(18),
                SupportedSurfaces = new HashSet<ChatSurfaceKind> { ChatSurfaceKind.PrimaryWindow, ChatSurfaceKind.OverflowMenu },
                Command = new RelayCommand(() =>
                {
                    if (!_disposed && settings.ShowChatTools) session.Capture(settings.Capture, false, ask: true);
                }),
                AttachInteraction = (_, control) =>
                {
                    control.Name = "FrameletAsk";
                    return control.Bind(AutomationProperties.NameProperty, title);
                }
            }));
            AddAttachment("posyra.framelet.attach", LocaleKey.Framelet_ChatCapture, TablerIconKind.Screenshot, false);
            AddAttachment("posyra.framelet.scroll", LocaleKey.Framelet_ChatScroll, TablerIconKind.ArrowsVertical, true);
        }
        if (session.CanAttachHistory)
            _history ??= MenuItem("posyra.framelet.history", LocaleKey.Framelet_ChatHistory, TablerIconKind.ClipboardText,
                session.AttachHistory, ChatSlotPlacement.After(ChatSlotIds.BuiltInAttachmentsClipboard));
        else { _history?.Dispose(); _history = null; }
        ConfigureStarters();
        if (!settings.AllowCompanionPins || !settings.CanPinText)
        {
            _pin?.Dispose();
            _pin = null;
            return;
        }
        var pinTitle = new DynamicLocaleKey(LocaleKey.Framelet_PinAnswer);
        _pin ??= chat.UI.Contribute(ChatSlotIds.TranscriptMessageFooter, new ChatActionContribution
        {
            Id = "posyra.framelet.pin-answer", TitleKey = pinTitle, IconKind = TablerIconKind.Pin,
            SupportedSurfaces = new HashSet<ChatSurfaceKind> { ChatSurfaceKind.PrimaryWindow },
            AttachInteraction = (surface, control) =>
            {
                if (surface.DataItem is not TurnFooterPresentationRow row || control is not Button button)
                    return Disposable.Empty;
                button.Name = "FrameletPinAnswer";
                var label = button.Bind(AutomationProperties.NameProperty, pinTitle);
                void Click(object? sender, RoutedEventArgs e)
                {
                    if (!_disposed && settings.ShowChatTools) session.PinVisibleAnswer(row);
                }
                button.Click += Click;
                return Disposable.Create(() =>
                {
                    button.Click -= Click;
                    label.Dispose();
                });
            }
        }, ChatSlotPlacement.After(ChatSlotIds.BuiltInTranscriptCopy));
    }

    // v1.1 adds a footer underneath the host's strategies. Keep v1.0 free of hidden
    // contributions and never override the built-in greeting, avatar or strategy grid.
    private void ConfigureStarters()
    {
        const string footer = "empty-state.footer";
        var options = (History: session.CanAttachHistory, Capsule: session.Settings.AllowChatletActions);
        if (_starterOptions == options || chat.UI.TryGetZoneHost(footer) is null) return;
        _starters?.Dispose();
        var surfaces = new HashSet<ChatSurfaceKind> { ChatSurfaceKind.PrimaryWindow };
        if (options.Capsule) surfaces.Add(ChatSurfaceKind.Capsule);
        _starters = chat.UI.Contribute(footer, new ChatViewContribution
        {
            Id = "posyra.framelet.starters", TitleKey = new DynamicLocaleKey(LocaleKey.Framelet_ChatCapture),
            SupportedSurfaces = surfaces, ViewFactory = surface => StarterRow(surface, options.History)
        }, ChatSlotPlacement.AtOrder(100));
        _starterOptions = options;
    }

    private ChatSurfaceViewLease StarterRow(ChatSurfaceContext surface, bool history)
    {
        var leases = new CompositeDisposable();
        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, ItemSpacing = 6, LineSpacing = 4 };
        Add("Capture", LocaleKey.Framelet_StartCapture, TablerIconKind.Screenshot, () => session.CaptureAttachment(false));
        if (history) Add("History", LocaleKey.Framelet_StartHistory, TablerIconKind.ClipboardText, session.AttachHistory);
        return new(row, leases);

        void Add(string name, string key, TablerIconKind icon, Action run)
        {
            var title = new DynamicLocaleKey(key);
            var label = new TextBlock { FontSize = 12, MaxWidth = 136, TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center };
            var button = new Button
            {
                Name = "FrameletStart" + name, MinHeight = 30, Padding = new Thickness(9, 4), CornerRadius = new CornerRadius(9),
                Content = Kit.Row(6, new TablerIcon { Kind = icon, Size = 15 }, label)
            };
            button.Classes.Add("Outline");
            button.Classes.Add("Compact");
            leases.Add(label.Bind(TextBlock.TextProperty, title));
            leases.Add(button.Bind(AutomationProperties.NameProperty, title));
            void Click(object? sender, RoutedEventArgs args)
            {
                if (_disposed || !session.Settings.ShowChatTools ||
                    surface.Kind == ChatSurfaceKind.Capsule && !session.Settings.AllowChatletActions) return;
                run();
            }
            button.Click += Click;
            leases.Add(Disposable.Create(() => button.Click -= Click));
            row.Children.Add(button);
        }
    }

    private void AddAttachment(string id, string title, TablerIconKind icon, bool scroll) =>
        _actions.Add(MenuItem(id, title, icon, () => session.CaptureAttachment(scroll),
            ChatSlotPlacement.After(ChatSlotIds.BuiltInAttachmentsScreenshot, scroll ? 1 : 0)));

    private IDisposable MenuItem(string id, string title, TablerIconKind icon, Action run, ChatSlotPlacement placement)
    {
        var item = new ChatMenuItemContribution
        {
            Id = id, TitleKey = new DynamicLocaleKey(title), IconKind = icon,
            Command = new RelayCommand(() =>
            {
                if (_disposed) return;
                // Keyboard invocation may consume Click before the API's auto-dismiss handler.
                // Close before capture so the menu is never part of the selected pixels.
                if (chat.UI.TryGetSlotControl(ChatSlotIds.BuiltInComposerAttachments) is Button { Flyout.IsOpen: true } button)
                    button.Flyout.Hide();
                run();
            })
        };
        var registration = chat.UI.ContributeMenuItem(ChatSlotIds.ComposerAttachmentsMenu, item, placement);
        // A closed flyout can retain a rendered menu item until the next compositor pass.
        return Disposable.Create(() => { item.Command = null; registration.Dispose(); });
    }

    private void Remove()
    {
        _starters?.Dispose();
        _starters = null;
        _starterOptions = null;
        _history?.Dispose();
        _history = null;
        _pin?.Dispose();
        _pin = null;
        for (var i = _actions.Count - 1; i >= 0; --i) _actions[i].Dispose();
        _actions.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        session.Settings.PropertyChanged -= Changed;
        Remove();
    }
}
