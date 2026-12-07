using System.Runtime.InteropServices;

namespace ClipNest.Platform.Shell;

/// <summary>
/// Minimal COM by vtable slot: AOT-safe and explicit. Slot numbers are documented where they are used and come from
/// the method order in the Windows SDK headers (IUnknown occupies 0–2).
/// </summary>
internal static unsafe class Com
{
    public static readonly Guid CLSID_ShellWindows = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
    public static readonly Guid IID_IShellWindows = new("85CB6900-4D95-11CF-960C-0080C7F4EE85");
    public static readonly Guid IID_IServiceProvider = new("6D5140C1-7436-11CE-8034-00AA006009FA");
    public static readonly Guid SID_STopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    public static readonly Guid IID_IShellBrowser = new("000214E2-0000-0000-C000-000000000046");
    public static readonly Guid IID_IFolderView = new("CDE725B0-CCC9-4519-917E-325D72FAB4CE");
    public static readonly Guid IID_IPersistFolder2 = new("1AC3D9F0-175C-11D1-95BE-00609797EA4F");
    public const uint CLSCTX_ALL = 0x17;

    public static void* Slot(nint obj, int index) => (*(void***)obj)[index];

    public static nint QueryInterface(nint obj, Guid iid) =>
        obj != 0 && Marshal.QueryInterface(obj, in iid, out var result) == 0 ? result : 0;

    public static void Release(nint obj)
    {
        if (obj != 0) Marshal.Release(obj);
    }

    /// <summary>VARIANT (24 bytes on 64-bit). Only VT_I4 is used.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Variant
    {
        public ushort vt;
        public ushort reserved1, reserved2, reserved3;
        public long value;
        public nint extra;
    }
}
