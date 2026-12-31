using System.Reactive.Disposables;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Platform;
using Everywhere.I18N;
using Everywhere.Modding.Testing;
using Everywhere.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Posyra.Framelet.Proof;

internal static class SidebarHeaderChecks
{
    // Keep an unrelated template on the start page so the drawer survives the package's retirement.
    public static async Task<IDisposable> OpenAsync(IModTestContext host, Action<bool, string> check)
    {
        var chat = host.Services.GetRequiredService<ChatWindow>();
        var sidebar = chat.RightSidebar;
        var title = new DirectLocaleKey("Fixture");
        var registration = sidebar.RegisterTabTemplate(new ChatRightSidebarTemplate(
            "fixture.sidebar", title, () => new ChatRightSidebarTab("fixture.sidebar", title, () => (new Border(), null))));
        var viewport = chat.FindControl<ScrollViewer>("RightSidebarTabsScrollViewer")!;
        var history = chat.FindControl<Control>("HistoryButton")!;
        var initial = viewport.Margin;
        chat.IsWindowPinned = true;
        chat.Show();
        chat.SizeToContent = SizeToContent.Manual;
        chat.ViewModel.PersistentState.ChatWindowRightSidebarDrawerWidth = 366;
        chat.Width = 400;
        chat.PlatformImpl!.Resize(new Size(400, 710), WindowResizeReason.User);
        sidebar.IsOpened = true;
        for (var i = 0; i < 14; i++)
        {
            await host.DrainUIAsync();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            await Task.Delay(25);
        }
        var end = history.TranslatePoint(new Point(history.Bounds.Width, 0), chat)!.Value.X;
        var start = viewport.TranslatePoint(default, chat)!.Value.X;
        check(chat.Morphology == ChatWindowMorphology.Compact && sidebar.ActiveTabId == "everywhere.tab.new" &&
            viewport.Bounds.Width > 0 && start > end,
            $"the native new-tab header clears history at minimum width ({start:0} > {end:0})");
        using (sidebar.OpenTab(new ChatRightSidebarTab("fixture.sidebar", title, () => (new Border(), null))))
        {
            await host.DrainUIAsync();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            check(sidebar.ActiveTabId == "fixture.sidebar" && viewport.TranslatePoint(default, chat)!.Value.X > end,
                "switching to a standalone host tab keeps the strip clear without opening a mod tab");
        }
        await host.DrainUIAsync();
        return Disposable.Create(() =>
        {
            check(viewport.Margin == initial && sidebar.IsOpened && sidebar.ActiveTabId == "everywhere.tab.new",
                "unload restores the host margin without dismissing another template's start page");
            registration.Dispose();
            chat.Hide();
        });
    }
}
