using Avalonia;
using Avalonia.Media;
using Posyra.Framelet.Services;

namespace Posyra.Framelet.Ui;

/// <summary>Foreground, quiet background, filled action and active action in the same hue.</summary>
internal sealed record Swatch(IBrush Ink, IBrush Tint, IBrush Solid, IBrush Active)
{
    public static Swatch From(PaletteChoice choice, bool dark) => (choice, dark) switch
    {
        (PaletteChoice.Sky, false) => Create("#165F99", "#E2F2FF", "#116CA8", "#095D98"),
        (PaletteChoice.Sky, true) => Create("#A4D8FF", "#203E59", "#8ACDFF", "#B3E2FF"),
        (PaletteChoice.Iris, false) => Create("#5D4DB4", "#F0EDFF", "#6558BD", "#5446AD"),
        (PaletteChoice.Iris, true) => Create("#CDC2FF", "#393355", "#BFB2FF", "#D2C9FF"),
        (PaletteChoice.Peach, false) => Create("#A23F56", "#FFEBEF", "#B24C60", "#9D354D"),
        (PaletteChoice.Peach, true) => Create("#FFBDCB", "#513341", "#FFABBA", "#FFC6D2"),
        (_, false) => Create("#066D66", "#DDF7EF", "#097A72", "#006960"),
        _ => Create("#95EBD4", "#19443F", "#80E3C8", "#A2F1D9")
    };

    private static Swatch Create(string ink, string tint, string solid, string active) =>
        new(Kit.Brush(ink), Kit.Brush(tint), Kit.Brush(solid), Kit.Brush(active));
}

internal sealed partial class Kit
{
    public bool IsDark { get; } = isDark;
    public ThemeChoice SourceTheme { get; init; }
    public Motion Motion { get; } = new(motion);
    public Swatch Main { get; } = Swatch.From(palette, isDark);
    public Swatch Sky { get; } = Swatch.From(PaletteChoice.Sky, isDark);
    public Swatch Mint { get; } = Swatch.From(PaletteChoice.Mint, isDark);
    public Swatch Iris { get; } = Swatch.From(PaletteChoice.Iris, isDark);
    public Swatch Peach { get; } = Swatch.From(PaletteChoice.Peach, isDark);
    public IBrush Accent => Main.Ink;
    public IBrush Tint => Main.Tint;
    public IBrush Solid => Main.Solid;
    public IBrush OnSolid { get; } = Brush(isDark ? "#102234" : "#FFFFFF");
    public IBrush Paper { get; } = Brush(isDark ? "#202D40" : "#FFFFFF");
    public IBrush Ground { get; } = Brush(isDark ? "#131E2E" : "#F4F8FB");
    public IBrush Raised { get; } = Brush(isDark ? "#2A394F" : "#F0F5F9");
    public IBrush Line { get; } = Brush(isDark ? "#364960" : "#DFE8EF");
    public IBrush Ink { get; } = Brush(isDark ? "#EFF6FF" : "#203448");
    public IBrush Muted { get; } = Brush(isDark ? "#AFC1D5" : "#526A7C");
    public IBrush Faint { get; } = Brush(isDark ? "#98B0C6" : "#5F7588");
    public IBrush Danger { get; } = Brush(isDark ? "#FFB79F" : "#AC3E39");
    public IBrush Warm { get; } = Brush(isDark ? "#493134" : "#FFF0E9");
    public IBrush Hover { get; } = Brush(isDark ? "#36465D" : "#E6EFF7");
    public IBrush Scrim { get; } = Brush(isDark ? "#A5091528" : "#8417263C");
    public IBrush Glass { get; } = Brush(isDark ? "#F5233247" : "#F8FCFEFF");

    public bool Matches(FrameletSettings settings) => SourceTheme == settings.Theme && IsDark == Dark(settings) && palette == settings.Palette && motion == settings.Motion;

    public static LinearGradientBrush Wash(IBrush from, IBrush to) => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, .82, RelativeUnit.Relative),
        GradientStops = [new GradientStop(((ISolidColorBrush)from).Color, 0), new GradientStop(((ISolidColorBrush)to).Color, 1)]
    };
}
