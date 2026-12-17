using System.Runtime.InteropServices;

namespace FarClaim.Desktop;

internal sealed class MacVoiceOver : IDisposable
{
    private const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";
    private const string ObjectiveC = "/usr/lib/libobjc.A.dylib";
    private const int NormalPriority = 50;
    private const int UrgentPriority = 90;
    private readonly nint framework;
    private readonly nint announcement;
    private readonly nint textKey;
    private readonly nint priorityKey;

    public static bool Supported => OperatingSystem.IsMacOSVersionAtLeast(10, 13);

    private MacVoiceOver(nint framework)
    {
        this.framework = framework;
        announcement = NSStringConstant(framework, "NSAccessibilityAnnouncementRequestedNotification");
        textKey = NSStringConstant(framework, "NSAccessibilityAnnouncementKey");
        priorityKey = NSStringConstant(framework, "NSAccessibilityPriorityKey");
    }

    public static MacVoiceOver? TryCreate()
    {
        if (!Supported || !NativeLibrary.TryLoad(AppKit, out var framework)) return null;
        try { return new(framework); }
        catch (EntryPointNotFoundException)
        {
            NativeLibrary.Free(framework);
            return null;
        }
    }

    public void Announce(string text, bool urgent)
    {
        var workspace = Send(GetClass("NSWorkspace"), Selector("sharedWorkspace"));
        if (workspace == 0 || !SendBool(workspace, Selector("isVoiceOverEnabled"))) return;
        var application = Send(GetClass("NSApplication"), Selector("sharedApplication"));
        if (application == 0 || !SendBool(application, Selector("isActive"))) return;

        var pool = Send(Send(GetClass("NSAutoreleasePool"), Selector("alloc")), Selector("init"));
        try
        {
            var message = MakeString(GetClass("NSString"), Selector("stringWithUTF8String:"), text);
            var priority = MakeNumber(GetClass("NSNumber"), Selector("numberWithInt:"), urgent ? UrgentPriority : NormalPriority);
            var info = Send(GetClass("NSMutableDictionary"), Selector("dictionary"));
            if (message == 0 || priority == 0 || info == 0) return;
            SetObject(info, Selector("setObject:forKey:"), message, textKey);
            SetObject(info, Selector("setObject:forKey:"), priority, priorityKey);
            PostAnnouncement(application, announcement, info);
        }
        finally { SendVoid(pool, Selector("drain")); }
    }

    public void Dispose() => NativeLibrary.Free(framework);

    private static nint NSStringConstant(nint handle, string name)
    {
        var value = Marshal.ReadIntPtr(NativeLibrary.GetExport(handle, name));
        return value != 0 ? value : throw new EntryPointNotFoundException(name);
    }

    [DllImport(AppKit, EntryPoint = "NSAccessibilityPostNotificationWithUserInfo")]
    private static extern void PostAnnouncement(nint element, nint notification, nint userInfo);

    [DllImport(ObjectiveC, EntryPoint = "objc_getClass")]
    private static extern nint GetClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(ObjectiveC, EntryPoint = "sel_registerName")]
    private static extern nint Selector([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint receiver, nint selector);
    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern void SendVoid(nint receiver, nint selector);
    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SendBool(nint receiver, nint selector);
    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern nint MakeString(nint receiver, nint selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern nint MakeNumber(nint receiver, nint selector, int value);
    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern void SetObject(nint receiver, nint selector, nint value, nint key);
}
