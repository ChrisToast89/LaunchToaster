using System.Diagnostics;
using System.Threading;

namespace LaunchToaster;

/// <summary>
/// Windows' own "Show desktop icons" setting (right-click the desktop > View). Changed with the
/// same command that menu sends, so Windows saves it (HideIcons in the registry), it lasts after
/// sign-out, and either place can undo it. The desktop's icons are drawn by Explorer, so this
/// only hides or shows them; nothing on the desktop is moved or deleted.
/// </summary>
static class DesktopIcons
{
    /// <summary>Whether the Windows desktop is showing its icons; null when the desktop can't be found (Explorer not running).</summary>
    public static bool? Visible() => Native.DesktopIconsVisible();

    /// <summary>Shows or hides the Windows desktop's icons. True once Explorer has made the change.</summary>
    public static bool Set(bool show)
    {
        if (Visible() is not bool now) return false;
        if (now == show) return true;
        if (!Native.ToggleDesktopIcons()) return false;
        // Explorer applies the change as it handles the command; give it a moment before calling it failed.
        var wait = Stopwatch.StartNew();
        while (wait.ElapsedMilliseconds < 1500)
        {
            if (Visible() == show) return true;
            Thread.Sleep(50);
        }
        return Visible() == show;
    }
}
