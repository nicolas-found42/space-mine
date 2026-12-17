using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

// MonoGame 3.8 DesktopGL creates its SDL window without SDL_WINDOW_ALLOW_HIGHDPI, and SDL only reads
// that flag at creation, so on Retina the OpenGL surface is point-sized and macOS magnifies it.
// SDL 2.32 sets the content view's wantsBestResolutionOpenGLSurface from that flag; setting it after
// creation gives a backing-pixel drawable. MonoGame still sizes the back buffer, mouse and window in
// points, so every layout, hotspot and pointer mapping stays in points and only the final copy to the
// back buffer is scaled: a pixel-sized GL viewport plus Drawing.RasterScale for that pass.
internal sealed partial class FarClaimGame
{
    private nint retinaWindow;
    private nint retinaView;
    private bool retinaChecked;
    private bool nativeBacking;
    private int backingScale = 1;

    private void InitializeNativeBacking(bool enabled)
    {
        nativeBacking = enabled && OperatingSystem.IsMacOS();
        if (!nativeBacking) return;
        if (!retinaChecked)
        {
            retinaChecked = true;
            retinaWindow = SdlCocoa.NSWindow(Window.Handle);
            retinaView = retinaWindow == 0 ? 0 : ObjC.Send(retinaWindow, ObjC.Sel("contentView"));
        }
        if (retinaView == 0 || !ObjC.RespondsTo(ObjC.ClassOf(retinaView), ObjC.Sel("setWantsBestResolutionOpenGLSurface:")))
        {
            nativeBacking = false;
            return;
        }
        ObjC.SendVoid(retinaView, ObjC.Sel("setWantsBestResolutionOpenGLSurface:"), true);
        UpdateOpenGLDrawable();
    }

    private void DisableNativeBacking()
    {
        if (retinaView != 0) ObjC.SendVoid(retinaView, ObjC.Sel("setWantsBestResolutionOpenGLSurface:"), false);
        UpdateOpenGLDrawable();
        nativeBacking = false;
        backingScale = 1;
    }

    private static void UpdateOpenGLDrawable()
    {
        var context = ObjC.Send(ObjC.Class("NSOpenGLContext"), ObjC.Sel("currentContext"));
        if (context != 0) ObjC.SendVoid(context, ObjC.Sel("update"));
    }

    // Whole backing pixels per point for the window's current screen: 2 on Retina, 1 elsewhere.
    private int MeasureBackingScale()
    {
        if (!nativeBacking || retinaWindow == 0) return 1;
        var factor = ObjC.SendDouble(retinaWindow, ObjC.Sel("backingScaleFactor"));
        return Math.Clamp((int)Math.Round(factor), 1, 3);
    }

    // Backing-store size of the content view in pixels, as AppKit reports it.
    private (int Width, int Height) BackingPixels()
    {
        if (retinaView == 0) return (0, 0);
        var bounds = ObjC.SendRect(retinaView, ObjC.Sel("bounds"));
        var backing = ObjC.SendRect(retinaView, ObjC.Sel("convertRectToBacking:"), bounds);
        return ((int)Math.Round(backing.Width), (int)Math.Round(backing.Height));
    }

    private void TrackBackingScale()
    {
        var scale = MeasureBackingScale();
        if (scale == backingScale) return;
        backingScale = scale;
        // A display change alters the drawable; let SDL's context pick up the new backing size.
        UpdateOpenGLDrawable();
    }

    // The default framebuffer is backing-sized while MonoGame's back buffer stays in points.
    // MonoGame flips viewport Y with the point height, so offset Y keeps the pixel viewport at the origin.
    private void BeginNativePresentation()
    {
        if (backingScale == 1) return;
        var size = GraphicsDevice.PresentationParameters;
        var width = size.BackBufferWidth * backingScale;
        var height = size.BackBufferHeight * backingScale;
        GraphicsDevice.Viewport = new Viewport(0, size.BackBufferHeight - height, width, height);
        draw.RasterScale = backingScale;
    }

    private void EndNativePresentation() => draw.RasterScale = 1;
}

// Probe-only readback of the default framebuffer, which MonoGame cannot read past its point-sized back buffer.
internal static class NativeFramebuffer
{
    private const string OpenGL = "/System/Library/Frameworks/OpenGL.framework/OpenGL";
    private const int ViewportQuery = 0x0BA2;
    private const int Rgba = 0x1908;
    private const int UnsignedByte = 0x1401;

    [System.Runtime.InteropServices.DllImport(OpenGL, EntryPoint = "glGetIntegerv")]
    private static extern void GetIntegers(int name, int[] values);
    [System.Runtime.InteropServices.DllImport(OpenGL, EntryPoint = "glReadPixels")]
    private static extern void ReadPixels(int x, int y, int width, int height, int format, int type, byte[] pixels);

    public static (int X, int Y, int Width, int Height) Viewport()
    {
        var values = new int[4];
        GetIntegers(ViewportQuery, values);
        return (values[0], values[1], values[2], values[3]);
    }

    // Rows come back bottom-up; the result is top-down RGBA.
    public static byte[] Read(int width, int height)
    {
        var raw = new byte[width * height * 4];
        ReadPixels(0, 0, width, height, Rgba, UnsignedByte, raw);
        var rows = new byte[raw.Length];
        var stride = width * 4;
        for (var y = 0; y < height; y++)
            Buffer.BlockCopy(raw, (height - 1 - y) * stride, rows, y * stride, stride);
        return rows;
    }
}
