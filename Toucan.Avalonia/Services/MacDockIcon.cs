using System.Runtime.InteropServices;
using Avalonia.Platform;

namespace Toucan.Avalonia.Services;

/// <summary>Keep the running Dock icon in sync with macOS, independently of the editor theme.</summary>
public static class MacDockIcon
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    public static void FollowSystemAppearance(IPlatformSettings? settings)
    {
        if (!PlatformService.IsMacOS) return;
        var bundled = IsInsideAppBundle(Environment.ProcessPath);
        var dark = settings?.GetColorValues().ThemeVariant == PlatformThemeVariant.Dark;
        // Keep the normal bundle icon until an override is needed.
        if (!bundled || dark) SetIcon(dark);
        if (settings is null) return;
        settings.ColorValuesChanged += (_, colors) =>
        {
            var next = colors.ThemeVariant == PlatformThemeVariant.Dark;
            if (dark == next) return;
            dark = next;
            global::Avalonia.Threading.Dispatcher.UIThread.Post(() => SetIcon(next));
        };
    }

    private static void SetIcon(bool dark)
    {
        var logo = dark ? "AppIcon.macOS.dark.png" : "AppIcon.macOS.png";
        try
        {
            using var stream = AssetLoader.Open(new Uri($"avares://Toucan/Assets/{logo}"));
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            Apply(buffer.ToArray());
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or DllNotFoundException or EntryPointNotFoundException)
        {
            ErrorReporter.LogOnly.Note(e, "Dock icon not set");
        }
    }

    /// <summary>Whether <paramref name="executable"/> runs from inside a <c>.app</c> bundle's <c>Contents/MacOS</c> folder.</summary>
    public static bool IsInsideAppBundle(string? executable) =>
        executable is not null && executable.Replace('\\', '/').Contains(".app/Contents/MacOS/", StringComparison.OrdinalIgnoreCase);

    private static void Apply(byte[] png)
    {
        var handle = GCHandle.Alloc(png, GCHandleType.Pinned);
        try
        {
            // [NSData dataWithBytes:length:] copies the bytes, so the pinned buffer can go afterwards.
            var data = SendBytes(Class("NSData"), Selector("dataWithBytes:length:"), handle.AddrOfPinnedObject(), (nuint)png.Length);
            var image = SendId(SendId(Class("NSImage"), Selector("alloc")), Selector("initWithData:"), data);
            if (image == IntPtr.Zero) return;
            var app = SendId(Class("NSApplication"), Selector("sharedApplication"));
            SendId(app, Selector("setApplicationIconImage:"), image);
            SendId(image, Selector("release"));
        }
        finally
        {
            handle.Free();
        }
    }

    private static IntPtr Class(string name) => objc_getClass(name);
    private static IntPtr Selector(string name) => sel_registerName(name);
    private static IntPtr SendId(IntPtr target, IntPtr selector) => Send(target, selector);

    [DllImport(ObjC, CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)] private static extern IntPtr objc_getClass([MarshalAs(UnmanagedType.LPStr)] string name);
    [DllImport(ObjC, CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)] private static extern IntPtr sel_registerName([MarshalAs(UnmanagedType.LPStr)] string name);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr Send(IntPtr target, IntPtr selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr SendId(IntPtr target, IntPtr selector, IntPtr argument);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr SendBytes(IntPtr target, IntPtr selector, IntPtr bytes, nuint length);
}
