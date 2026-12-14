using Avalonia.Input;
using Posyra.Framelet.Platform;
using Posyra.Framelet.Services;

namespace Posyra.Framelet.Proof;

internal static class ShortcutChecks
{
    public static void Run(Action<bool, string> check)
    {
        var slots = Shortcuts.Preferences(new FrameletSettings());
        check(slots[Command.Capture] == "F1" && slots[Command.Ask] == "F2" && slots[Command.Pin] == "F3", "F1 F2 F3 default to capture, ask and the live clipboard");
        check(Shortcuts.Parse(slots[Command.PinHistory]) is { Key: Key.F3, Modifiers: KeyModifiers.Shift } &&
            Shortcuts.Parse(slots[Command.PasteHistory]) is { Key: Key.V, IsValid: true }, "history paste and history pin are independent global shortcuts");
        check(Shortcuts.Parse(" f12 ") is { Key: Key.F12, IsValid: false } && Shortcuts.Parse("Ctrl + Shift + S") is { Key: Key.S, IsValid: true },
            "bare function keys use native registration and chords use the host");
        check(Shortcuts.Parse("Cmd+V") == Shortcuts.Parse("Meta+V") && Shortcuts.Parse("Control+Option+X") == Shortcuts.Parse("Ctrl+Alt+X"),
            "platform names normalize to the same shortcut");
        check(new[] { "", "A", "Shift+A", "Ctrl+", "9", "Ctrl+0", "Ctrl+F1,F2", "Ctrl+Ctrl+S", "Fn+Q", "LeftCtrl", "Ctrl+LeftAlt" }.All(k => Shortcuts.Parse(k) is null),
            "invalid shortcuts and unmodified typing never become global bindings");
    }
}
