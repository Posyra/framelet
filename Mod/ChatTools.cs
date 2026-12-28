using System.ComponentModel;
using System.Reactive.Disposables;
using Avalonia.Automation;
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
    private IDisposable? _history;
    private bool _disposed;

    public void Start()
    {
        session.Settings.PropertyChanged += Changed;
        Configure();
    }

    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(FrameletSettings.ShowChatTools) or nameof(FrameletSettings.CanPinText) or
            nameof(FrameletSettings.AllowCompanionPins) or nameof(FrameletSettings.IsClipboardEnabled))) return;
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
