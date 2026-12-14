using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Posyra.Framelet.Services;
using Tabler.Avalonia;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Ui;

internal enum Tone { Plain, Soft, Accent, Solid, Warning, Key }

/// <summary>Floating controls need a predictable contrast ratio against arbitrary desktop content.</summary>
internal sealed class Kit(bool isDark)
{
    public bool IsDark { get; } = isDark;
    public IBrush Paper { get; } = Brush(isDark ? "#142429" : "#FFFFFF");
    public IBrush Ground { get; } = Brush(isDark ? "#0D1A1F" : "#F3F6F6");
    public IBrush Raised { get; } = Brush(isDark ? "#21343A" : "#F0F4F5");
    public IBrush Line { get; } = Brush(isDark ? "#33484F" : "#DDE5E7");
    public IBrush Ink { get; } = Brush(isDark ? "#F0F8F7" : "#152F35");
    public IBrush Muted { get; } = Brush(isDark ? "#AAC1C6" : "#587077");
    public IBrush Faint { get; } = Brush(isDark ? "#91AAB0" : "#637B82");
    public IBrush Accent { get; } = Brush(isDark ? "#7CE6D2" : "#006C62");
    public IBrush Tint { get; } = Brush(isDark ? "#164842" : "#DCF6EF");
    public IBrush Solid { get; } = Brush(isDark ? "#85E9D5" : "#006E63");
    public IBrush OnSolid { get; } = Brush(isDark ? "#0D3733" : "#FFFFFF");
    public IBrush Danger { get; } = Brush(isDark ? "#FFA98F" : "#B1372B");
    public IBrush Warm { get; } = Brush(isDark ? "#50382F" : "#FFF0E6");
    public IBrush Hover { get; } = Brush(isDark ? "#30474F" : "#E3EBED");
    public ThemeVariant Theme => IsDark ? ThemeVariant.Dark : ThemeVariant.Light;

    public static Kit For(FrameletSettings settings) => new(settings.Theme == ThemeChoice.Dark ||
        settings.Theme == ThemeChoice.System && Application.Current?.ActualThemeVariant == ThemeVariant.Dark);
    public static IBrush Brush(string hex) => new ImmutableSolidColorBrush(Color.Parse(hex));
    public static IBrush Brush(SkiaSharp.SKColor color) => new ImmutableSolidColorBrush(Color.FromArgb(color.Alpha, color.Red, color.Green, color.Blue));

    public TextBlock Text(string? value, double size = 13, IBrush? color = null, FontWeight? weight = null, bool wrap = false)
    {
        return new TextBlock
        {
            Text = value, FontSize = size, Foreground = color ?? Ink, FontWeight = weight ?? FontWeight.Normal,
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis
        };
    }

    public TablerIcon Icon(Glyph glyph, double size = 17, IBrush? color = null)
    {
        var icon = new TablerIcon
        {
            Kind = glyph, Size = size, Width = size, Height = size, Foreground = color ?? Ink,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
        };
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        return icon;
    }

    public Border Card(Control content, double radius = 14, double padding = 14, IBrush? background = null, bool shadow = false)
    {
        // Isolate the shadow. Some Skia backends apply the framebuffer scaling twice to
        // descendants of a shadowed Border when rendering offscreen at non-unit DPI.
        if (shadow)
        {
            var backdrop = new Border
            {
                Margin = new Thickness(-padding - 1), IsHitTestVisible = false, CornerRadius = new CornerRadius(radius),
                Background = background ?? Paper, BorderBrush = Line, BorderThickness = new Thickness(1),
                BoxShadow = BoxShadows.Parse("0 7 25 0 #33052028, 0 1 4 0 #20052028")
            };
            content = new Panel { Children = { backdrop, content } };
        }
        return new Border
        {
            Background = background ?? Paper, BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(radius),
            Padding = new Thickness(padding), Child = content
        };
    }

    public Border Keycap(string key, bool isStrong = false)
    {
        var label = Text(key, 11.5, isStrong ? Accent : Muted, FontWeight.SemiBold);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        return new Border
        {
            CornerRadius = new CornerRadius(6), Background = isStrong ? Tint : Raised, BorderBrush = Line,
            BorderThickness = new Thickness(1), Padding = new Thickness(6, 2), MinHeight = 22, MinWidth = 24,
            VerticalAlignment = VerticalAlignment.Center, Child = label
        };
    }

    public Button Button(Glyph? icon, string? label, string tip, Action onClick, Tone tone = Tone.Plain, double height = 34, double iconSize = 17)
    {
        var color = Foreground(tone);
        var body = Row(6);
        body.VerticalAlignment = VerticalAlignment.Center;
        body.HorizontalAlignment = HorizontalAlignment.Center;
        if (icon is { } glyph) body.Children.Add(Icon(glyph, iconSize, color));
        if (!string.IsNullOrEmpty(label)) body.Children.Add(Text(label, 12.5, color, FontWeight.SemiBold));
        var button = Surface(body, tip, onClick, tone);
        button.Height = height;
        button.CornerRadius = new CornerRadius(8);
        button.Padding = new Thickness(string.IsNullOrEmpty(label) ? 0 : 11, 0);
        if (string.IsNullOrEmpty(label)) button.Width = height;
        if (tip.Length > 0 && label != tip) ToolTip.SetTip(button, tip);
        return button;
    }

    public Button Surface(Control content, string name, Action click, Tone tone = Tone.Plain)
    {
        var b = new Button
        {
            MinHeight = 0, MinWidth = 0, CornerRadius = new CornerRadius(10), Padding = default,
            Background = Background(tone), Foreground = Foreground(tone), BorderThickness = default, BorderBrush = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center, Content = content, Cursor = new Cursor(StandardCursorType.Hand),
            Template = new FuncControlTemplate<Button>((owner, _) => new ContentPresenter
            {
                [!ContentPresenter.ContentProperty] = owner[!ContentControl.ContentProperty],
                [!ContentPresenter.BackgroundProperty] = owner[!TemplatedControl.BackgroundProperty],
                [!ContentPresenter.BorderBrushProperty] = owner[!TemplatedControl.BorderBrushProperty],
                [!ContentPresenter.BorderThicknessProperty] = owner[!TemplatedControl.BorderThicknessProperty],
                [!ContentPresenter.CornerRadiusProperty] = owner[!TemplatedControl.CornerRadiusProperty],
                [!ContentPresenter.PaddingProperty] = owner[!TemplatedControl.PaddingProperty],
                HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center
            })
        };
        AutomationProperties.SetName(b, name);
        b.Tag = tone;
        b.PointerEntered += (_, _) => { if (b.Tag is Tone t) b.Background = t switch { Tone.Solid => Solid, Tone.Warning => Warm, Tone.Accent => Tint, _ => Hover }; };
        b.PointerExited += (_, _) => { if (b.Tag is Tone t) b.Background = Background(t); };
        b.PropertyChanged += (_, e) =>
        {
            if (e.Property == Avalonia.Controls.Button.IsPressedProperty || e.Property == InputElement.IsEffectivelyEnabledProperty)
                b.Opacity = !b.IsEffectivelyEnabled ? .38 : b.IsPressed ? .7 : 1;
        };
        b.Click += (_, _) => click();
        return b;
    }

    public void SetTone(Button b, Tone tone)
    {
        b.Tag = tone;
        b.Background = Background(tone);
        b.Foreground = Foreground(tone);
        if (b.Content is not StackPanel body) return;
        foreach (var child in body.Children)
        {
            if (child is TablerIcon icon) icon.Foreground = b.Foreground;
            if (child is TextBlock label) label.Foreground = b.Foreground;
        }
    }

    public Border Divider(bool vertical = false)
    {
        return new Border { Background = Line, Height = vertical ? 18 : 1, Width = vertical ? 1 : double.NaN,
            VerticalAlignment = VerticalAlignment.Center, Margin = vertical ? new Thickness(4, 0) : default };
    }

    // A candidate confirmation, cancellation or list-navigation key belongs to the IME.
    public static bool IsComposing(TextBox? input) => input is not null &&
        input.GetVisualDescendants().OfType<TextPresenter>().Any(p => !string.IsNullOrEmpty(p.PreeditText));

    public TextBox Input(string hint, bool isMultiline = false)
    {
        var input = new TextBox
        {
            PlaceholderText = hint, TextWrapping = isMultiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            AcceptsReturn = isMultiline, FontSize = 14, MinHeight = 36, CornerRadius = new CornerRadius(9),
            Padding = new Thickness(11, 8), Background = Raised, BorderBrush = Line, BorderThickness = new Thickness(1),
            Foreground = Ink, VerticalContentAlignment = isMultiline ? VerticalAlignment.Top : VerticalAlignment.Center
        };
        AutomationProperties.SetName(input, hint);
        return input;
    }

    private IBrush Background(Tone tone) => tone switch
    {
        Tone.Solid => Solid, Tone.Soft or Tone.Key => Raised, Tone.Accent => Tint, Tone.Warning => Warm, _ => Brushes.Transparent
    };

    private IBrush Foreground(Tone tone) => tone switch
    {
        Tone.Solid => OnSolid, Tone.Accent => Accent, Tone.Warning => Danger, Tone.Key => Muted, _ => Ink
    };

    public static StackPanel Row(double gap, params Control[] controls) => Stack(Orientation.Horizontal, gap, controls);
    public static StackPanel Col(double gap, params Control[] controls) => Stack(Orientation.Vertical, gap, controls);
    private static StackPanel Stack(Orientation direction, double gap, Control[] controls)
    {
        var panel = new StackPanel { Orientation = direction, Spacing = gap };
        panel.Children.AddRange(controls);
        return panel;
    }

    public static Grid Columns(string definition, double gap, params Control[] children)
    {
        var panel = new Grid { ColumnDefinitions = new ColumnDefinitions(definition), ColumnSpacing = gap };
        for (var i = 0; i < children.Length; i++) { Grid.SetColumn(children[i], i); panel.Children.Add(children[i]); }
        return panel;
    }

    public static Grid Rows(string definition, double gap, params Control[] children)
    {
        var panel = new Grid { RowDefinitions = new RowDefinitions(definition), RowSpacing = gap };
        for (var i = 0; i < children.Length; i++) { Grid.SetRow(children[i], i); panel.Children.Add(children[i]); }
        return panel;
    }

    public static ScrollViewer Scroll(Control content) => new()
    {
        Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };
}

internal static class Placement
{
    public static T Named<T>(this T value, string id) where T : Control
    {
        AutomationProperties.SetAutomationId(value, "Framelet." + id);
        return value;
    }

    public static T Margin<T>(this T value, double x, double y = 0) where T : Control
    {
        value.Margin = new Thickness(x, y);
        return value;
    }

    public static T Center<T>(this T value) where T : Control
    {
        value.VerticalAlignment = VerticalAlignment.Center;
        value.HorizontalAlignment = HorizontalAlignment.Center;
        return value;
    }
}

internal static class Alignment
{
    public static T CenterLeft<T>(this T value) where T : Control
    {
        value.VerticalAlignment = VerticalAlignment.Center;
        value.HorizontalAlignment = HorizontalAlignment.Stretch;
        return value;
    }
}
