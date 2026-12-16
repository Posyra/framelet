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
    private readonly Kit _kit;
    private readonly Border _card;
    private bool _leaving;

    public Feedback(FrameletSettings settings, IWindowHelper helper, string message, bool isError, Action? abort = null, PixelPoint? pointer = null)
    {
        var k = _kit = Kit.For(settings);
        Title = Core.Tr.Title;
        RequestedThemeVariant = k.Theme;
        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        ShowInTaskbar = false;
        Topmost = true;
        CanResize = false;
        ShowActivated = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        _message = k.Text(message, 13, k.Ink, FontWeight.Medium, true).Named("FeedbackText");
        _message.MaxWidth = 364;
        var icon = isError ? Glyph.InfoCircle : abort is null ? Glyph.CircleCheck : Glyph.Camera;
        var badge = new Border { Background = isError ? k.Warm : k.Tint, CornerRadius = new CornerRadius(10), Width = 31, Height = 31,
            VerticalAlignment = VerticalAlignment.Center, Child = k.Icon(icon, 19, isError ? k.Danger : k.Accent) };
        var content = Row(10, badge, _message);
        if (abort is not null) content.Children.Add(k.Button(Glyph.X, null, Of("取消倒计时", "Cancel countdown"), abort, height: 27).Named("AbortCountdown"));
        else _message.Margin = new Thickness(0, 0, 5, 0);
        Content = _card = k.Card(content, 16, 9, k.Glass).Named("Feedback");
        WindowStartupLocation = WindowStartupLocation.Manual;
        var place = FloatingPlacement.Choose(Screens, FloatingPosition.Display, pointer);
        void CenterToast(double width)
        {
            if (!double.IsFinite(width) || width <= 0) return;
            var x = place.Work.Center.X - (int)Math.Round(width * place.Density * .5);
            var target = new PixelPoint(x, place.Work.Y + (int)Math.Round(26 * place.Density));
            if (Position != target) Position = target;
        }
        _card.Measure(new Size(place.Work.Width / place.Density, double.PositiveInfinity));
        CenterToast(_card.DesiredSize.Width);
        k.Motion.Enter(_card, y: -4, scale: .965, duration: 175);
        SizeChanged += (_, e) => CenterToast(e.NewSize.Width);
        Opened += (_, _) =>
        {
            helper.SetWindowProperties(this, WindowInputMode.NonActivating, abort is not null, WindowLayer.Overlay);
            CenterToast(ClientSize.Width);
            if (abort is not null) return;
            _timer.Interval = TimeSpan.FromMilliseconds(isError ? 4300 : 1550);
            _timer.Start();
        };
        _timer.Tick += (_, _) =>
        {
            if (_leaving || k.Motion.Mode == MotionChoice.Off) { Close(); return; }
            _leaving = true;
            k.Motion.Leave(_card);
            _timer.Interval = TimeSpan.FromMilliseconds(145);
        };
        Closed += (_, _) => _timer.Stop();
    }

    public void SetMessage(string value)
    {
        if (_message.Text == value) return;
        _message.Text = value;
        _kit.Motion.Enter(_message, y: 3, duration: 145);
    }
}
