using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Posyra.Framelet.Platform;
using Posyra.Framelet.Services;

namespace Posyra.Framelet.Ui;

/// <summary>Never animate desktop pixels, pointer coordinates, layout or the result of a command.</summary>
internal sealed class Motion(MotionChoice preference)
{
    public MotionChoice Mode { get; } = MotionPreference.Resolve(preference);
    private static readonly Easing Ease = new CubicEaseOut();
    private static readonly Easing Glide = new QuinticEaseOut();
    private static readonly TransformOperations Still = Transform(0, 0, 1);
    private static readonly TransformOperations Press = Transform(0, 0, .946);
    private static readonly TransformOperations PressWide = Transform(0, .5, .987);
    private static readonly TransformOperations Lift = Transform(0, -2, 1);

    private static TransformOperations Transform(double x, double y, double scale)
    {
        var b = TransformOperations.CreateBuilder(2);
        b.AppendTranslate(x, y);
        b.AppendScale(scale, scale);
        return b.Build();
    }

    public void Interactive(Button button)
    {
        if (Mode == MotionChoice.Off) return;
        button.Transitions =
        [
            new BrushTransition { Property = TemplatedControl.BackgroundProperty, Duration = Ms(115), Easing = Ease },
            new BrushTransition { Property = TemplatedControl.BorderBrushProperty, Duration = Ms(125), Easing = Ease },
            new DoubleTransition { Property = Visual.OpacityProperty, Duration = Ms(85), Easing = Ease }
        ];
        if (Mode != MotionChoice.Full) return;
        button.RenderTransform = Still;
        button.Transitions.Add(new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = Ms(125), Easing = Glide });
        button.PropertyChanged += (_, e) =>
        {
            if (e.Property != Button.IsPressedProperty && e.Property != InputElement.IsPointerOverProperty) return;
            button.RenderTransform = button.IsPressed ? button.Bounds.Width > 100 ? PressWide : Press :
                button.IsPointerOver && button.Classes.Contains("framelet-lift") ? Lift : Still;
        };
    }

    public void Outline(Border border)
    {
        if (Mode != MotionChoice.Off)
            border.Transitions = [new BrushTransition { Property = Border.BorderBrushProperty, Duration = Ms(145), Easing = Ease }];
    }

    public void Fade(Control element, int duration = 105)
    {
        if (Mode != MotionChoice.Off)
            element.Transitions = [new DoubleTransition { Property = Visual.OpacityProperty, Duration = Ms(duration), Easing = Ease }];
    }

    public void Leave(Control element)
    {
        if (Mode == MotionChoice.Off) { element.Opacity = 0; return; }
        element.Transitions = [new DoubleTransition { Property = Visual.OpacityProperty, Duration = Ms(120), Easing = Ease }];
        if (Mode == MotionChoice.Full)
        {
            element.Transitions.Add(new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = Ms(135), Easing = Ease });
            element.RenderTransform = Transform(0, -3, .978);
        }
        element.Opacity = 0;
    }

    // A presentation container owns the transition. Its child buttons keep their own
    // hit targets, keyboard focus and independent pointer/press feedback throughout.
    public void Enter(Control surface, double y = 6, double x = 0, double scale = 1, int delay = 0, int duration = 210)
    {
        if (Mode == MotionChoice.Off) return;
        if (surface.IsAttachedToVisualTree()) { Start(); return; }
        surface.AttachedToVisualTree += Attach;
        void Attach(object? sender, VisualTreeAttachmentEventArgs e)
        {
            surface.AttachedToVisualTree -= Attach;
            Start();
        }
        void Start()
        {
            var reduced = Mode == MotionChoice.Reduced;
            var offset = reduced ? TimeSpan.Zero : Ms(delay);
            surface.Transitions = null;
            surface.Opacity = reduced ? .78 : .36;
            if (!reduced) surface.RenderTransform = Transform(x, y, scale);
            surface.Transitions =
            [
                new DoubleTransition { Property = Visual.OpacityProperty, Duration = Ms(reduced ? 85 : Math.Min(150, duration)), Delay = offset, Easing = Ease }
            ];
            if (!reduced)
                surface.Transitions.Add(new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = Ms(duration), Delay = offset, Easing = Glide });
            Dispatcher.UIThread.Post(() =>
            {
                surface.Opacity = 1;
                if (!reduced) surface.RenderTransform = Still;
            }, DispatcherPriority.Loaded);
        }
    }

    private static TimeSpan Ms(int value) => TimeSpan.FromMilliseconds(value);
}
