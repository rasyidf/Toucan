using Avalonia;
using Avalonia.Logging;
using Toucan.Avalonia.Services;

namespace Toucan.Avalonia;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--self-check"]) return SelfCheck.Run(Console.Out);

        // Before Avalonia, so a crash while it starts is in the log too.
        using var mutex = OperatingSystem.IsWindows() ? new Mutex(false, "ToucanAppMutex") : null;
        AppLogging.Start();
        try
        {
            var result = BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            if (result == 0) UpdateInstaller.ApplyOnExit();
            return result;
        }
        finally
        {
            AppLogging.Stop();
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().LogToDelegate(AppLogging.FromAvalonia, LogEventLevel.Warning);
}
