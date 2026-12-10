using System.Runtime.InteropServices;
using Avalonia.Platform;

namespace Toucan.Avalonia.Services;

/// <summary>
/// Gives the Dock the Toucan logo when Toucan runs as a bare executable, such as a development build.
/// </summary>
/// <remarks>
/// macOS takes the Dock icon from the app bundle's <c>CFBundleIconFile</c>, and Avalonia does not pass a
/// window's <c>Icon</c> on to the Dock, so outside a <c>.app</c> the Dock shows a generic executable.
/// Packaged builds have the bundle icon (packaging/build-macos-app.sh, from the same image) and are left alone.
/// </remarks>
public static class MacDockIcon
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    // The logo inset to Apple's icon grid (824 of 1024); the full-bleed logo.png would draw larger than other apps.
    private const string Logo = "avares://Toucan/Assets/AppIcon.macOS.png";

    /// <summary>Sets the Dock icon when running on macOS outside an app bundle. Never throws: a missing icon is cosmetic.</summary>
    public static void ApplyIfUnbundled()
    {
        if (!PlatformService.IsMacOS || IsInsideAppBundle(Environment.ProcessPath)) return;
        try
        {
            using var stream = AssetLoader.Open(new Uri(Logo));
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            Apply(buffer.ToArray());
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or DllNotFoundException or EntryPointNotFoundException)
        {
            System.Diagnostics.Trace.WriteLine($"Dock icon not set: {e.Message}");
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
