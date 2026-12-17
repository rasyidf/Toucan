namespace Toucan.Avalonia.Services;

/// <summary>
/// The last resort of "Quit now": if the app is still running a few seconds after the window was told to close
/// (a dialog that never returns, a handler that keeps failing), the process ends. The recovery draft is written
/// before this starts. Off unless the desktop app turns it on, so tests and the headless host never exit.
/// </summary>
public static class ForceQuitWatchdog
{
    private static int s_started;

    /// <summary>Set by the desktop app at startup.</summary>
    public static bool Enabled { get; set; }

    /// <summary>How long a normal shutdown gets before the process is ended.</summary>
    public static TimeSpan Delay { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Starts the countdown once; on a background thread, so it fires even when the UI thread is stuck.</summary>
    public static void Start()
    {
        if (!Enabled || Interlocked.Exchange(ref s_started, 1) == 1) return;
        new Thread(() =>
        {
            Thread.Sleep(Delay);
            ExitNow();
        })
        { IsBackground = true, Name = "Toucan quit watchdog" }.Start();
    }

    /// <summary>Ends the process now, after flushing the log.</summary>
    public static void ExitNow()
    {
        if (!Enabled) return;
        AppLogging.Warn("Toucan.Close", "Toucan did not exit after Quit now; ending the process");
        AppLogging.Stop();
        Environment.Exit(1);
    }
}
