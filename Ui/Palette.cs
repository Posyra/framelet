using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Posyra.Framelet.Services;

namespace Posyra.Framelet.Ui;

/// <summary>Foreground, quiet background, filled action and active action in the same hue.</summary>
internal sealed class Swatch
{
    public SolidColorBrush Ink { get; } = new();
    public SolidColorBrush Tint { get; } = new();
    public SolidColorBrush Solid { get; } = new();
    public SolidColorBrush Active { get; } = new();

    public void Copy(Swatch value)
    {
        Ink.Color = value.Ink.Color;
        Tint.Color = value.Tint.Color;
        Solid.Color = value.Solid.Color;
        Active.Color = value.Active.Color;
    }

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
        new() { Ink = { Color = Color.Parse(ink) }, Tint = { Color = Color.Parse(tint) },
            Solid = { Color = Color.Parse(solid) }, Active = { Color = Color.Parse(active) } };
}

internal sealed partial class Kit
{
    private readonly PaletteChoice _palette;
    private readonly MotionChoice _motion;
    private readonly Dictionary<PaletteChoice, SolidColorBrush> _samples = [];
    public bool IsDark { get; private set; }
    public ThemeChoice SourceTheme { get; }
    public Motion Motion { get; }
    public ThemeVariant Theme => SourceTheme == ThemeChoice.System ? ThemeVariant.Default : IsDark ? ThemeVariant.Dark : ThemeVariant.Light;
    public static Kit For(FrameletSettings settings) => new(ClientTheme.Dark, settings.Palette, settings.Motion, settings.Theme);
    public bool Matches(FrameletSettings settings) => SourceTheme == settings.Theme && _palette == settings.Palette && _motion == settings.Motion;

    public Kit(bool isDark, PaletteChoice palette, MotionChoice motion, ThemeChoice? theme = null)
    {
        SourceTheme = theme ?? (isDark ? ThemeChoice.Dark : ThemeChoice.Light);
        _palette = palette;
        _motion = motion;
        Motion = new Motion(motion);
        SyncTheme();
        ClientTheme.Track(this);
    }

    public Swatch Main { get; } = new();
    public Swatch Sky { get; } = new();
    public Swatch Mint { get; } = new();
    public Swatch Iris { get; } = new();
    public Swatch Peach { get; } = new();
    public IBrush Accent => Main.Ink;
    public IBrush Tint => Main.Tint;
    public IBrush Solid => Main.Solid;
    public SolidColorBrush OnSolid { get; } = new();
    public SolidColorBrush Paper { get; } = new();
    public SolidColorBrush Ground { get; } = new();
    public SolidColorBrush Raised { get; } = new();
    public SolidColorBrush Line { get; } = new();
    public SolidColorBrush Ink { get; } = new();
    public SolidColorBrush Muted { get; } = new();
    public SolidColorBrush Faint { get; } = new();
    public SolidColorBrush Danger { get; } = new();
    public SolidColorBrush Warm { get; } = new();
    public SolidColorBrush Hover { get; } = new();
    public SolidColorBrush Scrim { get; } = new();
    public SolidColorBrush Glass { get; } = new();
    public SolidColorBrush Field { get; } = new();
    private Color _primary;

    public IBrush Sample(PaletteChoice choice)
    {
        if (!_samples.TryGetValue(choice, out var brush)) _samples.Add(choice, brush = new SolidColorBrush(SampleColor(choice)));
        return brush;
    }

    private Color SampleColor(PaletteChoice choice) => choice == PaletteChoice.Everywhere ? _primary : Swatch.From(choice, IsDark).Solid.Color;

    // Client window and card fills contain transparency. Resolve them against the
    // client's opaque popup before drawing over an arbitrary desktop or screenshot.
    internal void SyncTheme()
    {
        var dark = IsDark = SourceTheme == ThemeChoice.Dark || SourceTheme == ThemeChoice.System && ClientTheme.Dark;
        var variant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        Color Get(string key, Color fallback) => ClientTheme.Read(key, variant, fallback);
        Color Pick(string key, uint light, uint night) => Get(key, Color.FromUInt32(dark ? night : light));
        var paper = Paper.Color = Pick("PopupBackgroundColor", 0xFFFDFCF9, 0xFF202020);
        var ink = Ink.Color = Pick("ForegroundColor", 0xFF101014, 0xFFFFFFFF);
        Ground.Color = Over(Pick("WindowBackgroundColor", 0xDEF5F3EE, 0xDE1A1A1A), paper);
        Line.Color = Pick("BorderColor", 0xFFD9D5CC, 0x90353535);
        var secondary = Pick("SecondaryCardBackgroundColor", 0x99E3E0D9, 0x9909090B);
        var bright = Pick("LightCardBackgroundColor", 0xB3FDFCF9, 0x0DFFFFFF);
        Raised.Color = Over(dark ? bright : secondary, paper);
        Field.Color = Over(dark ? bright : Pick("CardBackgroundColor", 0x66FBFAF7, 0x661A1A1A), Ground.Color);
        var muted = Pick("MutedColor", 0xFF68646D, 0xFFA0A0A9);
        Muted.Color = Readable(muted, Ground.Color, ink);
        Faint.Color = Readable(muted, Raised.Color, ink);
        Hover.Color = Over(Pick("GhostHoverColor", 0x7FE6E3DC, 0x7F454545), paper);
        Scrim.Color = Color.FromArgb(dark ? (byte)165 : (byte)132, 0, 0, 0);
        Glass.Color = Over(bright, paper);
        _primary = ClientTheme.Accent ?? Get("PrimaryColor", Color.FromRgb(0, 120, 215));
        var primary = _primary;
        var error = Pick("ErrorColor", 0xFFB4232E, 0xFFFF1744);
        Warm.Color = Soft("ErrorColor10", error);
        Danger.Color = Readable(error, Warm.Color, ink);
        if (_palette == PaletteChoice.Everywhere)
        {
            Apply(Main, primary, Soft("PrimaryColor10", primary));
            var info = Pick("InfoColor", 0xFF2B5E9E, 0xFF2979FF);
            var success = Pick("SuccessColor", 0xFF26774A, 0xFF00C853);
            Apply(Sky, info, Soft("InfoColor10", info));
            Apply(Mint, success, Soft("SuccessColor10", success));
            Apply(Iris, primary, Soft("PrimaryColor10", primary));
            Apply(Peach, error, Warm.Color);
        }
        else
        {
            Main.Copy(Swatch.From(_palette, dark));
            Sky.Copy(Swatch.From(PaletteChoice.Sky, dark));
            Mint.Copy(Swatch.From(PaletteChoice.Mint, dark));
            Iris.Copy(Swatch.From(PaletteChoice.Iris, dark));
            Peach.Copy(Swatch.From(PaletteChoice.Peach, dark));
        }
        var fill = Main.Solid.Color;
        var onFill = Get("PrimaryForegroundColor", Colors.White);
        OnSolid.Color = Contrast(fill, onFill) >= 4.5 ? onFill : BestText(fill);
        if (Contrast(OnSolid.Color, Main.Active.Color) < 4.5) Main.Active.Color = fill;
        foreach (var (choice, sample) in _samples) sample.Color = SampleColor(choice);

        Color Soft(string key, Color color)
        {
            var layer = Get(key, Color.FromArgb(26, color.R, color.G, color.B));
            // The accent event can precede ShadUI's replacement of the derived keys.
            return Over(Color.FromArgb(layer.A, color.R, color.G, color.B), paper);
        }
        void Apply(Swatch swatch, Color color, Color tint)
        {
            swatch.Solid.Color = color;
            swatch.Tint.Color = tint;
            swatch.Ink.Color = Readable(color, tint, ink);
            swatch.Active.Color = Mix(color, BestText(color) == Colors.Black ? Colors.White : Colors.Black, .10);
        }
    }

    private static Color Over(Color color, Color backing) => Mix(backing, color, color.A / 255d);
    private static Color Mix(Color from, Color to, double t)
    {
        byte Channel(byte a, byte b) => (byte)Math.Round(a + (b - a) * t);
        return Color.FromRgb(Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B));
    }

    private static Color BestText(Color surface) => Contrast(Colors.White, surface) >= 4.5 ? Colors.White : Colors.Black;
    private static Color Readable(Color color, Color surface, Color ink)
    {
        if (Contrast(color, surface) >= 4.5) return color;
        if (Contrast(ink, surface) < 4.5) ink = BestText(surface);
        for (var i = 1; i < 20; i++)
        {
            var candidate = Mix(color, ink, i / 20d);
            if (Contrast(candidate, surface) >= 4.5) return candidate;
        }
        return ink;
    }

    private static double Contrast(Color one, Color two)
    {
        static double Linear(byte channel)
        {
            var v = channel / 255d;
            return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        }
        static double Luminance(Color c) => .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);
        var a = Luminance(one);
        var b = Luminance(two);
        return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
    }

    public static LinearGradientBrush Wash(IBrush from, IBrush to) => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, .82, RelativeUnit.Relative),
        GradientStops = [Stop(from, 0), Stop(to, 1)]
    };

    private static GradientStop Stop(IBrush brush, double offset)
    {
        var stop = new GradientStop(((ISolidColorBrush)brush).Color, offset);
        if (brush is SolidColorBrush live) stop[!GradientStop.ColorProperty] = live[!SolidColorBrush.ColorProperty];
        return stop;
    }
}
