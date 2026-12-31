using System.Runtime.CompilerServices;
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

/// <summary>Animation never changes captured pixels, pointer coordinates or the result of a command.</summary>
internal sealed class Motion(MotionChoice preference)
{
    public MotionChoice Mode => MotionPreference.Resolve(preference);
    public bool CanMove(StyledElement target) => MotionPreference.Resolve(preference, target) == MotionChoice.Full;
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
        if (preference == MotionChoice.Reduced) return;
        var transitions = button.Transitions;
        var movement = new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = Ms(125), Easing = Glide };
        Refresh();
        button.PropertyChanged += (_, e) =>
        {
            if (e.Property == Button.IsPressedProperty || e.Property == InputElement.IsPointerOverProperty ||
                e.Property == ShadUI.MotionAssist.IsReducedMotionProperty) Refresh();
        };
        void Refresh()
        {
            if (button.Transitions != transitions) return;
            if (!CanMove(button))
            {
                if (transitions.Remove(movement)) button.RenderTransform = Still;
                return;
            }
            if (!transitions.Contains(movement))
            {
                button.RenderTransform = Still;
                transitions.Add(movement);
            }
            button.RenderTransform = button.IsPressed ? button.Bounds.Width > 100 ? PressWide : Press :
                button.IsPointerOver && button.Classes.Contains("framelet-lift") ? Lift : Still;
        }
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

    private sealed class Appearance
    {
        public int Generation;
        public IDisposable? Delay;
        public Action? Finish;
        public bool HitTest;
        public bool IsExiting => Finish is not null;
    }
    private readonly ConditionalWeakTable<Control, Appearance> _states = new();

    public bool Showing(Control element) => element.IsVisible && !(_states.TryGetValue(element, out var state) && state.IsExiting);

    public void Present(Control element, bool visible, double y = 4, double scale = .988, int duration = 165)
    {
        if (visible == Showing(element)) return;
        if (visible)
        {
            Enter(element, y, scale: scale, duration: duration);
            element.IsVisible = true;
        }
        else Exit(element, () => element.IsVisible = false, scale, -y * .6);
    }

    // Keep at most one outgoing modal per stack. A quick reopen finishes its cleanup
    // before constructing another input or handing a bitmap to a second surface.
    private readonly ConditionalWeakTable<Panel, Control> _outgoing = new();

    public void ClearOutgoing(Panel stack)
    {
        if (_outgoing.TryGetValue(stack, out var current) && _states.TryGetValue(current, out var state))
            FinishExit(current, state);
    }

    public void Retire(Panel stack, Control view, Action? release = null, bool scrim = false)
    {
        ClearOutgoing(stack);
        _outgoing.Add(stack, view);
        view.IsEnabled = false;
        Exit(view, () =>
        {
            _outgoing.Remove(stack);
            if (view.IsAttachedToVisualTree() && view.Parent == stack) stack.Children.Remove(view);
            release?.Invoke();
        }, scale: scrim ? 1 : .984, y: scrim ? 0 : 4, duration: 110);
    }

    // Exiting surfaces stop intercepting presses immediately. Their backing resources
    // remain alive through the last frame and are released even on hot unload.
    public void Exit(Control element, Action completed, double scale = .982, double y = -3, int duration = 118)
    {
        var state = _states.GetOrCreateValue(element);
        if (state.IsExiting) return;
        state.Generation++;
        if (Mode == MotionChoice.Off || !element.IsAttachedToVisualTree() || !element.IsEffectivelyVisible)
        {
            completed();
            return;
        }
        state.HitTest = element.IsHitTestVisible;
        element.IsHitTestVisible = false;
        state.Finish = completed;
        element.DetachedFromVisualTree += Detached;
        var ms = CanMove(element) ? duration : 72;
        Leave(element, scale, y, ms);
        state.Delay = DispatcherTimer.RunOnce(() => FinishExit(element, state), Ms(ms + 14));
    }

    private void Detached(object? sender, VisualTreeAttachmentEventArgs args)
    {
        if (sender is Control element && _states.TryGetValue(element, out var state)) FinishExit(element, state);
    }

    private void FinishExit(Control element, Appearance state, bool cancel = false)
    {
        if (state.Finish is not { } next) return;
        element.DetachedFromVisualTree -= Detached;
        state.Delay?.Dispose();
        state.Delay = null;
        state.Finish = null;
        element.IsHitTestVisible = state.HitTest;
        if (!cancel) next();
    }

    public void Leave(Control element, double scale = .978, double y = -3, int duration = 125)
    {
        if (Mode == MotionChoice.Off) { element.Opacity = 0; return; }
        var opacity = element.Opacity;
        var transform = element.RenderTransform;
        element.Transitions = null;
        element.Opacity = opacity;
        var full = CanMove(element);
        element.RenderTransform = full ? transform ?? Still : Still;
        element.Transitions = [new DoubleTransition { Property = Visual.OpacityProperty, Duration = Ms(duration), Easing = Ease }];
        if (full)
        {
            element.Transitions.Add(new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = Ms(duration), Easing = Ease });
            element.RenderTransform = Transform(0, y, scale);
        }
        element.Opacity = 0;
    }

    // A presentation container owns the transition. Its child buttons keep their own
    // hit targets, keyboard focus and independent pointer/press feedback throughout.
    public void Enter(Control surface, double y = 6, double x = 0, double scale = 1, int delay = 0, int duration = 210)
    {
        if (Mode == MotionChoice.Off) return;
        var state = _states.GetOrCreateValue(surface);
        var generation = ++state.Generation;
        var reversed = state.IsExiting;
        FinishExit(surface, state, cancel: true);
        // Prepare while detached or hidden. Native Show and visibility notifications can
        // paint synchronously, before Loaded or the first scheduled transition tick.
        var reduced = !CanMove(surface);
        var offset = reduced ? TimeSpan.Zero : Ms(delay);
        var opacity = reversed ? surface.Opacity : reduced ? .78 : .36;
        var transform = reversed ? surface.RenderTransform : Transform(x, y, scale);
        surface.Transitions = null;
        surface.Opacity = opacity;
        surface.RenderTransform = reduced ? Still : transform;
        surface.Transitions =
        [
            new DoubleTransition { Property = Visual.OpacityProperty, Duration = Ms(reduced ? 85 : Math.Min(150, duration)), Delay = offset, Easing = Ease }
        ];
        if (!reduced)
            surface.Transitions.Add(new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = Ms(duration), Delay = offset, Easing = Glide });
        if (surface.IsAttachedToVisualTree()) Start();
        else surface.AttachedToVisualTree += Attach;
        void Attach(object? sender, VisualTreeAttachmentEventArgs e)
        {
            surface.AttachedToVisualTree -= Attach;
            Start();
        }
        void Start()
        {
            if (generation != state.Generation) return;
            Dispatcher.UIThread.Post(() =>
            {
                if (generation != state.Generation) return;
                // A panel prepared while detached can inherit a reduction on insertion.
                if (!reduced && !CanMove(surface))
                {
                    surface.Transitions = null;
                    surface.RenderTransform = Still;
                    Fade(surface, 85);
                }
                surface.Opacity = 1;
                if (!reduced) surface.RenderTransform = Still;
            }, DispatcherPriority.Loaded);
        }
    }

    private static TimeSpan Ms(int value) => TimeSpan.FromMilliseconds(value);
}
