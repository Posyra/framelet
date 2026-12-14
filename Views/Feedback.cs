using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Everywhere.Interop;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using static Posyra.Framelet.Core.Tr;
using static Posyra.Framelet.Ui.Kit;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

/// <summary>Passive confirmation and cancellable countdown, never included in a capture.</summary>
internal sealed class Feedback : Window
{
    private readonly TextBlock _message;
    private readonly DispatcherTimer _timer = new();

    public Feedback(FrameletSettings settings, IWindowHelper helper, string message, bool isError, Action? abort = null)
    {
        var k = Kit.For(settings);
        Title = TrTitle();
        RequestedThemeVariant = k.Theme;
        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        ShowInTaskbar = false;
        Topmost = true;
        CanResize = false;
        ShowActivated = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        _message = k.Text(message, 13, k.Ink, FontWeight.Medium, true);
        _message.MaxWidth = 364;
        var icon = isError ? Glyph.InfoCircle : abort is null ? Glyph.CircleCheck : Glyph.Camera;
        var content = Row(9, k.Icon(icon, 18, isError ? k.Danger : k.Accent), _message);
        if (abort is not null) content.Children.Add(k.Button(Glyph.X, null, Of("取消倒计时", "Cancel countdown"), abort, height: 27));
        Content = k.Card(content, 12, 11);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Opened += (_, _) =>
        {
            helper.SetWindowProperties(this, WindowInputMode.NonActivating, abort is not null, WindowLayer.Overlay);
            if (Screens.Primary?.WorkingArea is { } screen)
            {
                var scale = OperatingSystem.IsMacOS() ? 1 : RenderScaling;
                Position = new PixelPoint(screen.Center.X - (int)(ClientSize.Width * scale / 2), screen.Y + (int)(30 * scale));
            }
            if (abort is not null) return;
            _timer.Interval = TimeSpan.FromMilliseconds(isError ? 4300 : 1550);
            _timer.Start();
        };
        _timer.Tick += (_, _) => Close();
        Closed += (_, _) => _timer.Stop();
    }

    public void SetMessage(string value) => _message.Text = value;
    private static string TrTitle() => Core.Tr.Title;
}
