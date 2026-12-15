// Adapted for Framelet from Posyra/context-insight under Apache-2.0.
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Everywhere.Configuration;
using Everywhere.I18N;
using Everywhere.Messages;
using Everywhere.Modding.Testing;
using Everywhere.ViewModels;
using Everywhere.Views.Modding;
using Everywhere.Views;
using Everywhere.Views.Pages;
using LiveMarkdown.Avalonia;
using Microsoft.Extensions.DependencyInjection;

namespace Posyra.Framelet.Proof;

internal static class ShowcaseChecks
{
    public static async Task RunAsync(IModTestContext host, string output, Action<bool, string> check)
    {
        // The SDK test container omits the process-wide locator used by UserProfilePresenter.
        var field = typeof(MainView).Assembly.GetType("Everywhere.Common.ServiceLocator")?.GetField("_serviceProvider",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var previous = field?.GetValue(null);
        MainView view;
        try
        {
            if (previous is null) field?.SetValue(null, host.Services);
            view = host.Services.GetRequiredService<MainView>();
        }
        finally { field?.SetValue(null, previous); }
        var main = host.Services.GetRequiredService<MainViewModel>();
        var parent = new Window { Content = view, Width = 1370, Height = 950 };
        var theme = Application.Current!.RequestedThemeVariant;
        async Task Drain(int count)
        {
            for (var n = 0; n < count; n++) { await host.DrainUIAsync(); await Task.Delay(25); }
            parent.UpdateLayout();
        }
        try
        {
            Application.Current.RequestedThemeVariant = ThemeVariant.Light;
            parent.Show();
            await Drain(12);
            await WalkAsync(host, main, parent, output, Drain, check);
        }
        finally
        {
            parent.Close();
            parent.Content = null;
            Application.Current.RequestedThemeVariant = theme;
        }
    }

    private static async Task WalkAsync(IModTestContext host, MainViewModel main, Window parent, string output,
        Func<int, Task> drain, Action<bool, string> check)
    {
        T? Find<T>(string suffix) where T : Control => parent.GetVisualDescendants().OfType<T>()
            .FirstOrDefault(c => AutomationProperties.GetAutomationId(c) == "Framelet.Showcase" + suffix);
        async Task WaitAsync(Func<bool> condition)
        {
            for (var i = 0; i < 90 && !condition(); i++) await drain(1);
            await drain(3);
        }
        void Save(string name)
        {
            using var bitmap = new RenderTargetBitmap(new PixelSize((int)parent.ClientSize.Width, (int)parent.ClientSize.Height), new Vector(96, 96));
            bitmap.Render(parent);
            bitmap.Save(Path.Combine(output, name + ".png"), PngBitmapEncoderOptions.Default);
        }
        void Tap(string suffix) => Click(Find<Button>(suffix)!);
        void Click(Button target)
        {
            var point = target.TranslatePoint(new Rect(target.Bounds.Size).Center, parent)!.Value;
            parent.MouseMove(point);
            parent.MouseDown(point, MouseButton.Left);
            parent.MouseUp(point, MouseButton.Left);
        }
        bool Ready() => Find<Image>(".Hero")?.Source is Bitmap &&
            Enumerable.Range(0, 6).All(i => Find<Image>($".Thumbnail.{i}")?.Source is Bitmap);
        // Match App.InitializeMarkdown for packaged SVG icons in the isolated application.
        AsyncImageLoader.DefaultDecoders = [SvgImageDecoder.Shared, DefaultBitmapDecoder.Shared];
        host.Services.GetRequiredService<PersistentState>().HasShownModdingIntroduction = true;
        async Task OpenViaHubAsync()
        {
            main.NavigateTo(main.Items.Single(i => i.Tag as string == HostChecks.Id).Route!);
            await drain(14);
            Click(PickerChecks.Find<Button>(parent, "Settings"));
        }
        await OpenViaHubAsync();
        await WaitAsync(Ready);
        check(parent.GetVisualDescendants().OfType<ModDetailPage>().Any(c => c.ViewModel.ActiveDetailMod?.Id == HostChecks.Id),
            "the Home preferences button opens the installed Framelet package by its manifest ID");
        await drain(8);
        Save("mod-showcase");
        var content = Find<StackPanel>("");
        var detail = parent.GetVisualDescendants().OfType<ModDetailPage>().FirstOrDefault();
        var markdown = detail?.GetVisualDescendants().OfType<ModReadmeMarkdownRenderer>().FirstOrDefault();
        check(Ready() && content?.IsEffectivelyVisible == true && detail?.ViewModel.ActiveDetailMod?.Id == HostChecks.Id && markdown is { IsVisible: true },
            "the mod overview displays one local hero and six thumbnails alongside the original Markdown");
        if (!Ready() || content is null || detail is null || markdown is null)
        {
            Console.WriteLine($"      Detail={detail?.ViewModel.ActiveDetailMod?.Id}, gallery={content is not null}, readme={markdown is not null}, host={main.SelectedItem?.Route?.GetType().Name}");
            return;
        }
        check(detail.GetVisualDescendants().OfType<Image>().FirstOrDefault(i => i.Name == "DetailModIconImage")?.Source is not null, "the mod manifest provides a decodable logo to the real host icon loader");
        check(markdown.TranslatePoint(default, content)?.Y >= content.Bounds.Height && !markdown.AllowLocalLinks,
            "the README stays below the gallery with host link restrictions intact");
        Image[] GalleryImages() => [Find<Image>(".Hero")!, .. Enumerable.Range(0, 6).Select(i => Find<Image>($".Thumbnail.{i}")!)];
        var initial = GalleryImages();
        var previous = Find<Image>(".Hero")!.Source;
        Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
        await WaitAsync(() => Find<Image>(".Hero")?.Source is { } current && !ReferenceEquals(previous, current));
        check(!ReferenceEquals(previous, Find<Image>(".Hero")?.Source), "dark mode refreshes the header artwork in place");
        Save("mod-showcase-dark");
        Application.Current!.RequestedThemeVariant = ThemeVariant.Light;
        await drain(8);
        Tap(".Open.0");
        await WaitAsync(() => Find<Image>(".Image")?.Source is Bitmap);
        check(Find<Border>(".Viewer")?.IsEffectivelyVisible == true && Find<Image>(".Image")?.Source is Bitmap { PixelSize.Width: >= 1000 },
            "clicking a screenshot opens its full-resolution preview");
        if (Find<Border>(".Viewer") is null) return;
        Save("mod-preview");
        Tap(".Next");
        await WaitAsync(() => Find<Image>(".Image")?.Source is Bitmap { PixelSize.Width: 1254 });
        check(Find<Image>(".Image")?.Source is Bitmap { PixelSize.Width: 1254 }, "next displays the full loupe example");
        var selection = Find<Image>(".Image")?.Source;
        parent.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        await WaitAsync(() => Find<Image>(".Image")?.Source is Bitmap current && !ReferenceEquals(current, selection));
        check(Find<Image>(".Image")?.Source is Bitmap { PixelSize.Width: 1254 }, "keyboard navigation reaches the annotation example");
        Tap(".Zoom");
        await drain(4);
        var scroll = Find<Image>(".Image")?.FindAncestorOfType<ScrollViewer>();
        check(scroll is not null && scroll.Extent.Width > scroll.Viewport.Width, "actual-size preview supports scrolling");
        parent.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await WaitAsync(() => Find<Border>(".Viewer") is null);
        check(Find<Border>(".Viewer") is null && Find<Button>(".Open.2")?.IsFocused == true, "Escape closes the preview and returns focus to its thumbnail");
        var lang = LocaleManager.CurrentLocale;
        LocaleManager.CurrentLocale = lang == LocaleName.En ? LocaleName.ZhHans : LocaleName.En;
        await WaitAsync(() => Ready() && !ReferenceEquals(Find<StackPanel>(""), content));
        check(initial.All(i => i.Source is null), "relocalizing releases all seven previous gallery bitmaps");
        check(Ready() && AutomationProperties.GetName(Find<Button>(".Open.0")!) == (lang == LocaleName.En ? "帧贴工作台" : "Workspace") &&
            parent.GetVisualDescendants().OfType<StackPanel>().Count(c => AutomationProperties.GetAutomationId(c) == "Framelet.Showcase") == 1,
            "language switching updates the example captions without duplicating the gallery");
        LocaleManager.CurrentLocale = lang;
        await WaitAsync(() => Ready() && AutomationProperties.GetName(Find<Button>(".Open.0")!) == (lang == LocaleName.En ? "Workspace" : "帧贴工作台"));
        var originalSize = parent.ClientSize;
        foreach (var width in new[] { 840, 638, 460 })
        {
            parent.Width = width;
            parent.PlatformImpl!.Resize(new Size(width, 810), WindowResizeReason.User);
            await drain(8);
            var gallery = Find<StackPanel>("")!;
            var text = parent.GetVisualDescendants().OfType<ModReadmeMarkdownRenderer>().FirstOrDefault();
            var overflow = gallery.GetVisualDescendants().OfType<Button>().Any(c => c.TranslatePoint(default, gallery)?.X < -1 ||
                c.TranslatePoint(new Point(c.Bounds.Width, 0), gallery)?.X > gallery.Bounds.Width + 1);
            check(gallery.Bounds.Width > 0 && !overflow && text?.TranslatePoint(default, gallery)?.Y >= gallery.Bounds.Height,
                $"preview tiles and reading column fit at {width}px ({gallery.Bounds.Width:0}px available)");
            if (width == 638) Save("mod-showcase-narrow");
        }
        parent.Width = originalSize.Width;
        parent.PlatformImpl!.Resize(originalSize, WindowResizeReason.User);
        await drain(12);
        var tabs = Find<StackPanel>("")!.FindAncestorOfType<TabControl>() ?? throw new InvalidOperationException("Missing overview tabs");
        tabs.SetCurrentValue(TabControl.SelectedIndexProperty, 1);
        await drain(12);
        check(Find<StackPanel>("")?.IsEffectivelyVisible != true, "gallery stays off the native settings tab");
        tabs.SetCurrentValue(TabControl.SelectedIndexProperty, 0);
        await WaitAsync(Ready);
        var images = GalleryImages();
        if (host.Mods.IsAvailable("everywhere.speech"))
        {
            main.NavigateTo(MainViewNavigateMessage.ToMod("everywhere.speech"));
            await drain(18);
            check(Find<StackPanel>("") is null && parent.GetVisualDescendants().OfType<ModDetailPage>().Any(c => c.ViewModel.ActiveDetailMod?.Id == "everywhere.speech"),
                "other mod descriptions remain untouched");
        }
        main.NavigateTo(host.Services.GetServices<IMainViewNavigationItem>().OfType<HomePage>().Single());
        bool Released() => Find<StackPanel>("") is null && images.All(i => i.Source is null);
        await WaitAsync(Released);
        check(Released() && parent.GetVisualDescendants().OfType<HomePage>().Any(h => h.IsEffectivelyVisible),
            $"leaving mod details drops gallery bitmaps and restores Home ({images.Count(i => i.Source is null)}/7 released)");

        main.NavigateTo(MainViewNavigateMessage.ToMod(HostChecks.Id));
        await WaitAsync(Ready);
        Find<Button>(".Open.3")?.BringIntoView();
        await drain(16);
        Tap(".Open.3");
        await WaitAsync(() => Find<Image>(".Image")?.Source is Bitmap);
        check(Find<Border>(".Viewer")?.IsEffectivelyVisible == true, "the AI example is open before a hot disable");
        var close = Find<Button>(".Close")!;
        ToolTip.SetShowDelay(close, 30);
        await drain(8);
        parent.MouseMove(close.TranslatePoint(new Rect(close.Bounds.Size).Center, parent)!.Value);
        await WaitAsync(() => ToolTip.GetIsOpen(close));
        check(ToolTip.GetIsOpen(close), "the host's native preview tooltip is open during disable");
        var disabled = await host.ModManager.SetEnabledAsync(HostChecks.Id, false);
        await drain(8);
        check(!ToolTip.GetIsOpen(close), "disabling the mod leaves no floating preview tips over the original guide");
        foreach (var diagnostic in disabled.Diagnostics) Console.WriteLine("      " + diagnostic);
        check(!host.ModManager.IsRestartRequired && disabled.Diagnostics.Count == 0 && Find<Border>(".Viewer") is null && Find<StackPanel>("") is null &&
            parent.GetVisualDescendants().OfType<ModReadmeMarkdownRenderer>().Any(c => c.Text?.Length > 100),
            $"disabling with a preview open restores the plain guide and retires the mod ({disabled.Status})");
        var enabled = await host.ModManager.SetEnabledAsync(HostChecks.Id, true);
        await WaitAsync(Ready);
        check(Ready() && host.Mods.IsAvailable(HostChecks.Id), $"enabling from the already open details page mounts fresh examples ({enabled.Status})");
        main.NavigateTo(host.Services.GetServices<IMainViewNavigationItem>().OfType<HomePage>().Single());
        await drain(15);
    }
}
