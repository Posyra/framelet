using Avalonia;
using Posyra.Framelet.Services;
using ShadUI;

namespace Posyra.Framelet.Platform;

internal static class MotionPreference
{
    public static MotionChoice Resolve(MotionChoice value, StyledElement? target = null)
    {
        if (value != MotionChoice.System) return value;
        // Everywhere resolves the system preference and its own override. Read it live,
        // including inherited reductions, without rooting the mod in a static event.
        return MotionAssist.IsReducedMotion || target is not null && MotionAssist.GetIsReducedMotion(target)
            ? MotionChoice.Reduced : MotionChoice.Full;
    }
}
