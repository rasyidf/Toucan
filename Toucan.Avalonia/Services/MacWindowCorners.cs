using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace Toucan.Avalonia.Services;

/// <summary>
/// Clips a window's content to the rounded corners macOS gives its frame.
/// </summary>
/// <remarks>
/// AppKit draws titled windows with rounded corners, but Avalonia's windows are non-opaque and
/// their content layer does not clip, so with the client area extended the content paints square
/// corners over the rounded frame. Masking the content view's layer to the frame's own radius
/// restores the native shape. Full-screen windows have no corners, so the mask is lifted there.
/// </remarks>
public static class MacWindowCorners
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    /// <summary>The radius used when AppKit does not report one (macOS 11–15 titled windows).</summary>
    public const double FallbackRadius = 10;

    /// <summary>Keeps <paramref name="window"/>'s content clipped to its corners. Does nothing outside macOS.</summary>
    public static void Attach(Window window)
    {
        if (!PlatformService.IsMacOS) return;
        window.Opened += (_, _) => Apply(window);
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty) Apply(window);
        };
    }

    private static void Apply(Window window)
    {
        if (window.TryGetPlatformHandle() is not { HandleDescriptor: "NSWindow", Handle: var nsWindow } || nsWindow == IntPtr.Zero) return;
        var content = Send(nsWindow, "contentView");
        if (content == IntPtr.Zero) return;
        SendBool(content, "setWantsLayer:", true);
        var layer = Send(content, "layer");
        if (layer == IntPtr.Zero) return;
        var radius = window.WindowState == WindowState.FullScreen ? 0 : FrameRadius(nsWindow);
        SendDouble(layer, "setCornerRadius:", radius);
        SendBool(layer, "setMasksToBounds:", radius > 0);
    }

    /// <summary>The frame's radius from AppKit (16 on macOS 26), or <see cref="FallbackRadius"/>.</summary>
    private static double FrameRadius(IntPtr nsWindow)
    {
        var selector = sel_registerName("_cornerRadius");
        if (!RespondsTo(nsWindow, sel_registerName("respondsToSelector:"), selector)) return FallbackRadius;
        var radius = GetDouble(nsWindow, selector);
        return radius > 0 ? radius : FallbackRadius;
    }

    private static IntPtr Send(IntPtr target, string selector) => GetId(target, sel_registerName(selector));
    private static void SendBool(IntPtr target, string selector, bool value) => SetBool(target, sel_registerName(selector), value);
    private static void SendDouble(IntPtr target, string selector, double value) => SetDouble(target, sel_registerName(selector), value);

    [DllImport(ObjC, CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)] private static extern IntPtr sel_registerName([MarshalAs(UnmanagedType.LPStr)] string name);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr GetId(IntPtr target, IntPtr selector);
    // arm64 and x86_64 both return doubles through plain objc_msgSend here (no _fpret on arm64).
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern double GetDouble(IntPtr target, IntPtr selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern void SetDouble(IntPtr target, IntPtr selector, double value);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern void SetBool(IntPtr target, IntPtr selector, [MarshalAs(UnmanagedType.I1)] bool value);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")][return: MarshalAs(UnmanagedType.I1)] private static extern bool RespondsTo(IntPtr target, IntPtr selector, IntPtr query);
}
