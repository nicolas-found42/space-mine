using System.Runtime.InteropServices;

namespace FarClaim.Desktop;

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct NSRect(double X, double Y, double Width, double Height);

// Objective-C runtime calls shared by the AppKit bridges. objc_msgSend is bound once per
// signature; on arm64 every struct return also goes through objc_msgSend, while x64 needs the
// _stret entry for NSRect (32 bytes).
internal static class ObjC
{
    private const string Runtime = "/usr/lib/libobjc.A.dylib";
    public const string AppKitPath = "/System/Library/Frameworks/AppKit.framework/AppKit";

    [DllImport(Runtime, EntryPoint = "objc_getClass")]
    public static extern nint Class([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Runtime, EntryPoint = "sel_registerName")]
    public static extern nint Sel([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Runtime, EntryPoint = "objc_allocateClassPair")]
    public static extern nint AllocateClassPair(nint superclass, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, nint extraBytes);
    [DllImport(Runtime, EntryPoint = "objc_registerClassPair")]
    public static extern void RegisterClassPair(nint cls);
    [DllImport(Runtime, EntryPoint = "class_addMethod")]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool AddMethod(nint cls, nint selector, nint implementation, [MarshalAs(UnmanagedType.LPUTF8Str)] string types);
    [DllImport(Runtime, EntryPoint = "class_respondsToSelector")]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool RespondsTo(nint cls, nint selector);
    [DllImport(Runtime, EntryPoint = "object_getClass")]
    public static extern nint ClassOf(nint instance);

    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    public static extern nint Send(nint receiver, nint selector);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    public static extern nint Send(nint receiver, nint selector, nint argument);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    public static extern nint Send(nint receiver, nint selector, nuint argument);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    public static extern nint SendString(nint receiver, nint selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string argument);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    public static extern void SendVoid(nint receiver, nint selector);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    public static extern void SendVoid(nint receiver, nint selector, nint argument);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    public static extern void SendVoid(nint receiver, nint selector, [MarshalAs(UnmanagedType.I1)] bool argument);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    public static extern void SendVoid(nint receiver, nint selector, NSRect argument);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool SendBool(nint receiver, nint selector);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    public static extern double SendDouble(nint receiver, nint selector);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    public static extern nuint SendUInt(nint receiver, nint selector);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    public static extern nint SendElement(nint receiver, nint selector, nint role, NSRect frame, nint label, nint parent);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    private static extern NSRect SendRectArm(nint receiver, nint selector);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    private static extern NSRect SendRectArm(nint receiver, nint selector, NSRect argument);
    [DllImport(Runtime, EntryPoint = "objc_msgSend_stret")]
    private static extern void SendRectX64(out NSRect result, nint receiver, nint selector);
    [DllImport(Runtime, EntryPoint = "objc_msgSend_stret")]
    private static extern void SendRectX64(out NSRect result, nint receiver, nint selector, NSRect argument);

    public static NSRect SendRect(nint receiver, nint selector)
    {
        if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64) return SendRectArm(receiver, selector);
        SendRectX64(out var result, receiver, selector);
        return result;
    }

    public static NSRect SendRect(nint receiver, nint selector, NSRect argument)
    {
        if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64) return SendRectArm(receiver, selector, argument);
        SendRectX64(out var result, receiver, selector, argument);
        return result;
    }

    public static nint String(string text) => SendString(Class("NSString"), Sel("stringWithUTF8String:"), text);

    public static string? Read(nint text) =>
        text == 0 ? null : Marshal.PtrToStringUTF8(Send(text, Sel("UTF8String")));

    public static nint NewPool() => Send(Send(Class("NSAutoreleasePool"), Sel("alloc")), Sel("init"));
    public static void Drain(nint pool) => SendVoid(pool, Sel("drain"));

    public static nint Constant(nint framework, string name)
    {
        var value = Marshal.ReadIntPtr(NativeLibrary.GetExport(framework, name));
        return value != 0 ? value : throw new EntryPointNotFoundException(name);
    }
}

// SDL owns the NSWindow behind MonoGame's window handle; SDL_GetWindowWMInfo is the supported way to reach it.
internal static class SdlCocoa
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int WindowInfo(nint window, nint info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Version(nint version);

    private const int CocoaSubsystem = 4;

    public static nint NSWindow(nint sdlWindow)
    {
        if (!OperatingSystem.IsMacOS() || sdlWindow == 0) return 0;
        var path = Path.Combine(AppContext.BaseDirectory, "runtimes", "osx", "native", "libSDL2-2.0.0.dylib");
        if (!NativeLibrary.TryLoad(path, out var library)) return 0;
        var info = Marshal.AllocHGlobal(256);
        try
        {
            for (var i = 0; i < 256; i++) Marshal.WriteByte(info, i, 0);
            if (!NativeLibrary.TryGetExport(library, "SDL_GetVersion", out var version) ||
                !NativeLibrary.TryGetExport(library, "SDL_GetWindowWMInfo", out var query)) return 0;
            // SDL_SysWMinfo starts with the caller's SDL_version; the Cocoa union member is an NSWindow* at offset 8.
            Marshal.GetDelegateForFunctionPointer<Version>(version)(info);
            if (Marshal.GetDelegateForFunctionPointer<WindowInfo>(query)(sdlWindow, info) == 0) return 0;
            return Marshal.ReadInt32(info, 4) == CocoaSubsystem ? Marshal.ReadIntPtr(info, 8) : 0;
        }
        finally
        {
            Marshal.FreeHGlobal(info);
            NativeLibrary.Free(library);
        }
    }
}

internal readonly record struct AccessibleControl(int Index, NSRect Frame, string Label, bool Enabled, string? Reason);

internal readonly record struct ExportedElement(string Role, string Label, bool Enabled, string? Help, NSRect Frame,
    NSRect ScreenFrame, bool ParentIsView, bool Pressable);

// Mirrors the immediate-mode hotspots into AppKit as NSAccessibilityElement children of SDL's content
// view, so VoiceOver can move through the controls of the current screen and press them.
internal sealed class MacAccessibilityTree : IDisposable
{
    private const string ElementClass = "FarClaimAccessibleControl";
    private static PressHandler? pressImplementation;
    private static MacAccessibilityTree? active;
    private readonly nint framework;
    private readonly nint window;
    private readonly nint view;
    private readonly nint elementClass;
    private readonly nint buttonRole;
    private readonly nint groupRole;
    private readonly nint layoutChanged;
    private readonly List<nint> elements = [];

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool PressHandler(nint self, nint selector);

    public event Action<int>? Pressed;

    private MacAccessibilityTree(nint framework, nint window, nint view, nint elementClass)
    {
        this.framework = framework;
        this.window = window;
        this.view = view;
        this.elementClass = elementClass;
        buttonRole = ObjC.Constant(framework, "NSAccessibilityButtonRole");
        groupRole = ObjC.Constant(framework, "NSAccessibilityGroupRole");
        layoutChanged = ObjC.Constant(framework, "NSAccessibilityLayoutChangedNotification");
    }

    public int Count => elements.Count;

    public static MacAccessibilityTree? TryCreate(nint sdlWindow)
    {
        if (!OperatingSystem.IsMacOSVersionAtLeast(10, 13) || !NativeLibrary.TryLoad(ObjC.AppKitPath, out var framework)) return null;
        try
        {
            var window = SdlCocoa.NSWindow(sdlWindow);
            var view = window == 0 ? 0 : ObjC.Send(window, ObjC.Sel("contentView"));
            var cls = view == 0 ? 0 : RegisterElementClass();
            if (cls == 0)
            {
                NativeLibrary.Free(framework);
                return null;
            }
            var tree = new MacAccessibilityTree(framework, window, view, cls);
            active = tree;
            return tree;
        }
        catch (EntryPointNotFoundException)
        {
            NativeLibrary.Free(framework);
            return null;
        }
    }

    private static nint RegisterElementClass()
    {
        var existing = ObjC.Class(ElementClass);
        if (existing != 0) return existing;
        var parent = ObjC.Class("NSAccessibilityElement");
        if (parent == 0) return 0;
        var cls = ObjC.AllocateClassPair(parent, ElementClass, 0);
        if (cls == 0) return 0;
        pressImplementation ??= Press;
        ObjC.AddMethod(cls, ObjC.Sel("accessibilityPerformPress"), Marshal.GetFunctionPointerForDelegate(pressImplementation), "c@:");
        ObjC.RegisterClassPair(cls);
        return cls;
    }

    // AppKit calls this on the main thread, which is also MonoGame's loop thread; the game queues the
    // activation for its next update instead of running a deck change in the middle of event pumping.
    private static bool Press(nint self, nint selector)
    {
        var identifier = ObjC.Read(ObjC.Send(self, ObjC.Sel("accessibilityIdentifier")));
        if (active is not { } tree || identifier is null || !identifier.StartsWith("control-", StringComparison.Ordinal) ||
            !int.TryParse(identifier.AsSpan(8), out var index)) return false;
        tree.Pressed?.Invoke(index);
        return true;
    }

    public void Publish(string title, IReadOnlyList<AccessibleControl> controls)
    {
        var pool = ObjC.NewPool();
        try
        {
            var flipped = ObjC.SendBool(view, ObjC.Sel("isFlipped"));
            var height = ObjC.SendRect(view, ObjC.Sel("bounds")).Height;
            var children = ObjC.Send(ObjC.Class("NSMutableArray"), ObjC.Sel("arrayWithCapacity:"), (nuint)controls.Count);
            foreach (var element in elements) ObjC.SendVoid(element, ObjC.Sel("release"));
            elements.Clear();
            for (var i = 0; i < controls.Count; i++)
            {
                var control = controls[i];
                var frame = control.Frame;
                // Hotspot rectangles are top-left based; AppKit views are bottom-left based unless flipped.
                var local = flipped ? frame : frame with { Y = height - frame.Y - frame.Height };
                var element = ObjC.SendElement(elementClass, ObjC.Sel("accessibilityElementWithRole:frame:label:parent:"),
                    buttonRole, default, ObjC.String(control.Label), view);
                if (element == 0) continue;
                ObjC.Send(element, ObjC.Sel("retain"));
                elements.Add(element);
                ObjC.SendVoid(element, ObjC.Sel("setAccessibilityFrameInParentSpace:"), local);
                ObjC.SendVoid(element, ObjC.Sel("setAccessibilityEnabled:"), control.Enabled);
                ObjC.SendVoid(element, ObjC.Sel("setAccessibilityIdentifier:"), ObjC.String($"control-{control.Index}"));
                if (!string.IsNullOrWhiteSpace(control.Reason))
                    ObjC.SendVoid(element, ObjC.Sel("setAccessibilityHelp:"), ObjC.String(control.Reason));
                ObjC.SendVoid(children, ObjC.Sel("addObject:"), element);
            }
            ObjC.SendVoid(view, ObjC.Sel("setAccessibilityElement:"), true);
            ObjC.SendVoid(view, ObjC.Sel("setAccessibilityRole:"), groupRole);
            ObjC.SendVoid(view, ObjC.Sel("setAccessibilityLabel:"), ObjC.String(title));
            ObjC.SendVoid(view, ObjC.Sel("setAccessibilityChildren:"), children);
            PostLayoutChanged(view, layoutChanged);
        }
        finally { ObjC.Drain(pool); }
    }

    public void Clear()
    {
        if (elements.Count == 0) return;
        var pool = ObjC.NewPool();
        try
        {
            ObjC.SendVoid(view, ObjC.Sel("setAccessibilityChildren:"), ObjC.Send(ObjC.Class("NSArray"), ObjC.Sel("array")));
            foreach (var element in elements) ObjC.SendVoid(element, ObjC.Sel("release"));
            elements.Clear();
        }
        finally { ObjC.Drain(pool); }
    }

    // Reads the tree back through the same NSAccessibility protocol VoiceOver's server uses.
    public (string Title, List<ExportedElement> Elements) Export()
    {
        var pool = ObjC.NewPool();
        try
        {
            var title = ObjC.Read(ObjC.Send(view, ObjC.Sel("accessibilityLabel"))) ?? "";
            var children = ObjC.Send(view, ObjC.Sel("accessibilityChildren"));
            var count = children == 0 ? 0 : (int)ObjC.SendUInt(children, ObjC.Sel("count"));
            var result = new List<ExportedElement>(count);
            for (var i = 0; i < count; i++)
            {
                var element = ObjC.Send(children, ObjC.Sel("objectAtIndex:"), (nuint)i);
                result.Add(new(
                    ObjC.Read(ObjC.Send(element, ObjC.Sel("accessibilityRole"))) ?? "",
                    ObjC.Read(ObjC.Send(element, ObjC.Sel("accessibilityLabel"))) ?? "",
                    ObjC.SendBool(element, ObjC.Sel("isAccessibilityEnabled")),
                    ObjC.Read(ObjC.Send(element, ObjC.Sel("accessibilityHelp"))),
                    ObjC.SendRect(element, ObjC.Sel("accessibilityFrameInParentSpace")),
                    ObjC.SendRect(element, ObjC.Sel("accessibilityFrame")),
                    ObjC.Send(element, ObjC.Sel("accessibilityParent")) == view,
                    ObjC.RespondsTo(ObjC.ClassOf(element), ObjC.Sel("accessibilityPerformPress"))));
            }
            return (title, result);
        }
        finally { ObjC.Drain(pool); }
    }

    public bool PressElement(int index)
    {
        if (index < 0 || index >= elements.Count) return false;
        return ObjC.SendBool(elements[index], ObjC.Sel("accessibilityPerformPress"));
    }

    public NSRect ViewBounds => ObjC.SendRect(view, ObjC.Sel("bounds"));
    public nint Window => window;
    public nint View => view;

    [DllImport(ObjC.AppKitPath, EntryPoint = "NSAccessibilityPostNotification")]
    private static extern void PostLayoutChanged(nint element, nint notification);

    public void Dispose()
    {
        Clear();
        if (active == this) active = null;
        NativeLibrary.Free(framework);
    }
}
