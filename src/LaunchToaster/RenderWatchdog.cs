using System;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Threading;

namespace LaunchToaster;

/// <summary>
/// Restarts WPF's render loop when it stalls. While a fullscreen app (a game, or a video played
/// fullscreen in a browser) owns the display, Windows can report frames as "not presented", and
/// WPF can then leave layout and drawing work queued with nothing scheduled to run it. The shelf
/// keeps taking clicks but never redraws, so it looks frozen while the app sits idle. Every
/// second this checks for queued render work with no render pending and, if that lasts, asks
/// WPF to render again. It reads WPF internals through reflection. If they ever change, it logs
/// that and stays off; it never affects the shelf otherwise.
/// </summary>
static class RenderWatchdog
{
    const BindingFlags Inst = BindingFlags.Instance | BindingFlags.NonPublic;

    static object? _context;
    static FieldInfo? _callbacks, _renderOp, _isRendering;
    static MethodInfo? _postRender;
    static DispatcherTimer? _timer;
    static int _strikes;

    /// <summary>How many times the render loop had to be restarted this run.</summary>
    public static int Restarts { get; private set; }

    public static void Start(Dispatcher ui)
    {
        try
        {
            var type = typeof(CompositionTarget).Assembly.GetType("System.Windows.Media.MediaContext", throwOnError: true)!;
            var from = type.GetMethod("From", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, [typeof(Dispatcher)]);
            _context = from?.Invoke(null, [ui]);
            _callbacks = type.GetField("_invokeOnRenderCallbacks", Inst);
            _renderOp = type.GetField("_currentRenderOp", Inst);
            _isRendering = type.GetField("_isRendering", Inst);
            _postRender = type.GetMethod("PostRender", Inst, Type.EmptyTypes);
            if (_context == null || _callbacks == null || _renderOp == null || _isRendering == null || _postRender == null)
                throw new MissingMemberException("WPF's render internals have changed");
        }
        catch (Exception ex)
        {
            Diagnostics.Log($"Render watchdog is off: {ex.Message}");
            return;
        }
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Check(), ui);
        _timer.Start();
    }

    public static void Stop() => _timer?.Stop();

    /// <summary>Number of render callbacks WPF has queued while no render is scheduled, or 0 when all is well.</summary>
    public static int StalledWork()
    {
        if (_context == null) return 0;
        var list = _callbacks!.GetValue(_context);
        int waiting = list?.GetType().GetProperty("Count")?.GetValue(list) as int? ?? 0;
        if (waiting == 0 || _renderOp!.GetValue(_context) != null || (bool)_isRendering!.GetValue(_context)!) return 0;
        return waiting;
    }

    static void Check()
    {
        try
        {
            int waiting = StalledWork();
            if (waiting == 0) { _strikes = 0; return; }
            if (++_strikes < 2) return;   // the same for 2 checks in a row: it isn't about to clear by itself
            _strikes = 0;
            Restarts++;
            if (Restarts <= 20 || Restarts % 100 == 0)
                Diagnostics.Log($"Rendering had stalled with {waiting} update(s) waiting; restarted it (restart {Restarts}).");
            _postRender!.Invoke(_context, null);
        }
        catch (Exception ex)
        {
            _timer?.Stop();
            Diagnostics.Log($"Render watchdog stopped: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
