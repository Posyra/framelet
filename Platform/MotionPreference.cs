using System.Runtime.InteropServices;
using Posyra.Framelet.Services;

namespace Posyra.Framelet.Platform;

internal static class MotionPreference
{
    // ShadUI introduced this public preference after Canary 44. Read its current value
    // without subscribing a collectible delegate to a process-wide event.
    private static readonly Func<bool>? HostReducesMotion = typeof(ShadUI.ShadWindow).Assembly
        .GetType("ShadUI.MotionAssist")?.GetProperty("IsReducedMotion")?.GetMethod?.CreateDelegate<Func<bool>>();

    public static MotionChoice Resolve(MotionChoice value)
    {
        if (value != MotionChoice.System) return value;
        if (HostReducesMotion?.Invoke() == true) return MotionChoice.Reduced;
        if (OperatingSystem.IsMacOS())
        {
            var workspace = Apple.Send(Apple.objc_getClass("NSWorkspace"), "sharedWorkspace");
            if (workspace != 0 && (byte)Apple.Send(workspace, "accessibilityDisplayShouldReduceMotion") != 0) return MotionChoice.Reduced;
        }
        if (OperatingSystem.IsWindows() && SystemParametersInfoW(0x1042, 0, out var animate, 0) && animate == 0)
            return MotionChoice.Reduced;
        return MotionChoice.Full;
    }

    // SPI_GETCLIENTAREAANIMATION, query only.
    [DllImport("user32", ExactSpelling = true)]
    private static extern bool SystemParametersInfoW(uint action, uint param, out int value, uint flags);
}
