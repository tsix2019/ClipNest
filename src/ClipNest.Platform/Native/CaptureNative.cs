using System.Runtime.InteropServices;
using ClipNest.Platform.Capture;

namespace ClipNest.Platform.Native;

// Imports used by screenshots (capture overlay, grabber, window detection, drawing).

internal static unsafe partial class User32
{
    public const int SM_XVIRTUALSCREEN = 76, SM_YVIRTUALSCREEN = 77, SM_CXVIRTUALSCREEN = 78, SM_CYVIRTUALSCREEN = 79;
    public const uint CURSOR_SHOWING = 0x1;
    public const uint DI_NORMAL = 0x3;
    public const nint WS_EX_TRANSPARENT = 0x20;
    public const nint WS_EX_LAYERED = 0x80000;
    public const uint CS_DBLCLKS = 0x8;
    public const uint WM_PAINT = 0x000F, WM_ERASEBKGND = 0x0014, WM_SETCURSOR = 0x0020, WM_MOUSEMOVE = 0x0200;
    public const uint WM_LBUTTONDOWN = 0x0201, WM_LBUTTONDBLCLK = 0x0203, WM_RBUTTONDOWN = 0x0204;
    public const uint WM_MBUTTONDOWN = 0x0207, WM_MOUSEWHEEL = 0x020A, WM_CHAR = 0x0102;
    public const uint WM_ACTIVATE = 0x0006, WM_KILLFOCUS = 0x0008, WM_CAPTURECHANGED = 0x0215;
    public const uint WM_IME_STARTCOMPOSITION = 0x010D, WM_IME_COMPOSITION = 0x010F;
    public const uint WM_DPICHANGED = 0x02E0, WM_DISPLAYCHANGE = 0x007E;
    public const uint SWP_SHOWWINDOW = 0x0040;
    public const nint HWND_TOPMOST = -1;
    public const int IDC_ARROW = 32512, IDC_IBEAM = 32513, IDC_CROSS = 32515, IDC_HAND = 32649;
    public const uint MK_SHIFT = 0x4, MK_CONTROL = 0x8;
    public const int VK_ESCAPE = 0x1B, VK_RETURN = 0x0D, VK_BACK = 0x08, VK_TAB = 0x09, VK_DELETE = 0x2E;
    public const int VK_LEFT = 0x25, VK_UP = 0x26, VK_RIGHT = 0x27, VK_DOWN = 0x28;

    [StructLayout(LayoutKind.Sequential)]
    public struct CURSORINFO
    {
        public uint cbSize;
        public uint flags;
        public nint hCursor;
        public POINT ptScreenPos;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PAINTSTRUCT
    {
        public nint hdc;
        public int fErase;
        public RECT rcPaint;
        public int fRestore;
        public int fIncUpdate;
        public fixed byte rgbReserved[32];
    }

    [LibraryImport(Lib)] public static partial int GetSystemMetrics(int index);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetCursorInfo(ref CURSORINFO info);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool DrawIconEx(nint hdc, int x, int y, nint icon, int cx, int cy, uint step, nint brush, uint flags);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool EnumDisplayMonitors(nint hdc, RECT* clip, delegate* unmanaged<nint, nint, RECT*, nint, int> callback, nint data);
    [LibraryImport(Lib)] public static partial nint MonitorFromRect(in RECT rect, uint flags);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool EnumWindows(delegate* unmanaged<nint, nint, int> callback, nint data);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool EnumChildWindows(nint parent, delegate* unmanaged<nint, nint, int> callback, nint data);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetWindowRect(nint hwnd, out RECT rect);
    [LibraryImport(Lib)] public static partial nint GetParent(nint hwnd);
    [LibraryImport(Lib)] public static partial nint LoadCursorW(nint instance, nint name);
    [LibraryImport(Lib)] public static partial nint SetCursor(nint cursor);
    [LibraryImport(Lib)] public static partial nint BeginPaint(nint hwnd, out PAINTSTRUCT ps);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool EndPaint(nint hwnd, in PAINTSTRUCT ps);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool InvalidateRect(nint hwnd, RECT* rect, [MarshalAs(UnmanagedType.Bool)] bool erase);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool UpdateWindow(nint hwnd);
    [LibraryImport(Lib)] public static partial nint SetCapture(nint hwnd);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool ReleaseCapture();
    [LibraryImport(Lib)] public static partial nint SetFocus(nint hwnd);
    [LibraryImport(Lib)] public static partial nint SetActiveWindow(nint hwnd);
    [LibraryImport(Lib)] public static partial uint GetDoubleClickTime();
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetCursorPos(int x, int y);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool TranslateMessage(in MSG msg);
    [LibraryImport(Lib)] public static partial nint DispatchMessageW(in MSG msg);

    // ---- scrolling screenshots ----
    public const uint INPUT_MOUSE = 0;
    public const uint MOUSEEVENTF_WHEEL = 0x0800;

    /// <summary>INPUT for mouse events (union sized like the keyboard INPUT: 40 bytes on 64-bit).</summary>
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    public struct MOUSE_INPUT
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public int dx;
        [FieldOffset(12)] public int dy;
        [FieldOffset(16)] public uint mouseData;
        [FieldOffset(20)] public uint dwFlags;
        [FieldOffset(24)] public uint time;
        [FieldOffset(32)] public nint dwExtraInfo;
    }

    [LibraryImport(Lib, EntryPoint = "SendInput")] public static partial uint SendMouseInput(uint count, MOUSE_INPUT* inputs, int size);

    // ---- pin windows ----
    public const uint CS_DROPSHADOW = 0x00020000;
    public const uint LWA_ALPHA = 0x2;
    public const uint TME_LEAVE = 0x2;
    public const uint WM_MOUSELEAVE = 0x02A3, WM_NCLBUTTONDOWN = 0x00A1, WM_MBUTTONUP = 0x0208;
    public const nint HTCAPTION = 2;

    [StructLayout(LayoutKind.Sequential)]
    public struct TRACKMOUSEEVENT
    {
        public uint cbSize;
        public uint dwFlags;
        public nint hwndTrack;
        public uint dwHoverTime;
    }

    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetLayeredWindowAttributes(nint hwnd, uint key, byte alpha, uint flags);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool TrackMouseEvent(ref TRACKMOUSEEVENT tme);
    [LibraryImport(Lib)] public static partial nint SendMessageW(nint hwnd, uint msg, nint wParam, nint lParam);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf16)] public static partial int MessageBoxW(nint hwnd, string text, string caption, uint type);
}

internal static unsafe partial class Gdi32
{
    public const uint SRCCOPY = 0x00CC0020;
    public const uint CAPTUREBLT = 0x40000000;
    public const int HALFTONE = 4, COLORONCOLOR = 3;

    [LibraryImport(Lib)] public static partial nint CreateCompatibleDC(nint hdc);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool DeleteDC(nint hdc);
    [LibraryImport(Lib)] public static partial nint CreateDIBSection(nint hdc, BITMAPINFOHEADER* bmi, uint usage, out void* bits, nint section, uint offset);
    [LibraryImport(Lib)] public static partial nint SelectObject(nint hdc, nint obj);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool BitBlt(nint dst, int x, int y, int w, int h, nint src, int sx, int sy, uint rop);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool StretchBlt(nint dst, int x, int y, int w, int h, nint src, int sx, int sy, int sw, int sh, uint rop);
    [LibraryImport(Lib)] public static partial int SetStretchBltMode(nint hdc, int mode);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GdiFlush();
}

internal static unsafe partial class Dwmapi
{
    public const uint DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    public const uint DWMWA_CLOAKED = 14;

    [LibraryImport("dwmapi.dll")] public static partial int DwmGetWindowAttribute(nint hwnd, uint attr, void* value, int size);
}

internal static unsafe partial class Imm32
{
    public const uint CFS_POINT = 0x0002;
    public const uint CFS_CANDIDATEPOS = 0x0040;

    [StructLayout(LayoutKind.Sequential)]
    public struct COMPOSITIONFORM
    {
        public uint dwStyle;
        public User32.POINT ptCurrentPos;
        public User32.RECT rcArea;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct CANDIDATEFORM
    {
        public uint dwIndex;
        public uint dwStyle;
        public User32.POINT ptCurrentPos;
        public User32.RECT rcArea;
    }

    [LibraryImport("imm32.dll")] public static partial nint ImmGetContext(nint hwnd);
    [LibraryImport("imm32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool ImmReleaseContext(nint hwnd, nint himc);
    [LibraryImport("imm32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool ImmSetCompositionWindow(nint himc, in COMPOSITIONFORM form);
    [LibraryImport("imm32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool ImmSetCandidateWindow(nint himc, in CANDIDATEFORM form);
}

internal static unsafe partial class Comdlg32
{
    public const uint OFN_OVERWRITEPROMPT = 0x2, OFN_NOCHANGEDIR = 0x8, OFN_PATHMUSTEXIST = 0x800, OFN_EXPLORER = 0x80000;

    [StructLayout(LayoutKind.Sequential)]
    public struct OPENFILENAMEW
    {
        public uint lStructSize;
        public nint hwndOwner;
        public nint hInstance;
        public char* lpstrFilter;
        public char* lpstrCustomFilter;
        public uint nMaxCustFilter;
        public uint nFilterIndex;
        public char* lpstrFile;
        public uint nMaxFile;
        public char* lpstrFileTitle;
        public uint nMaxFileTitle;
        public char* lpstrInitialDir;
        public char* lpstrTitle;
        public uint Flags;
        public ushort nFileOffset;
        public ushort nFileExtension;
        public char* lpstrDefExt;
        public nint lCustData;
        public nint lpfnHook;
        public char* lpTemplateName;
        public nint pvReserved;
        public uint dwReserved;
        public uint FlagsEx;
    }

    [LibraryImport("comdlg32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetSaveFileNameW(ref OPENFILENAMEW ofn);
    [LibraryImport("comdlg32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetOpenFileNameW(ref OPENFILENAMEW ofn);
}

/// <summary>GDI+ flat API (gdiplus.dll ships with every Windows). Every call returns a status; 0 = Ok.</summary>
internal static unsafe partial class Gdiplus
{
    private const string Lib = "gdiplus.dll";

    public const int UnitPixel = 2;
    public const int SmoothingModeAntiAlias = 4;
    public const int PixelOffsetModeHalf = 4;
    public const int TextRenderingHintAntiAliasGridFit = 3;
    public const int LineCapRound = 2, LineCapFlat = 0;
    public const int LineJoinRound = 2;
    public const int FillModeAlternate = 0;
    public const int CombineModeReplace = 0;
    public const int FontStyleRegular = 0, FontStyleBold = 1;
    public const int StringAlignmentNear = 0, StringAlignmentCenter = 1;
    public const int StringFormatFlagsNoClip = 0x4000, StringFormatFlagsNoWrap = 0x1000;
    public const int InterpolationModeNearestNeighbor = 5;

    [StructLayout(LayoutKind.Sequential)]
    public struct StartupInput
    {
        public uint GdiplusVersion;
        public nint DebugEventCallback;
        public int SuppressBackgroundThread;
        public int SuppressExternalCodecs;
    }

    [LibraryImport(Lib)] public static partial int GdiplusStartup(out nint token, in StartupInput input, nint output);
    [LibraryImport(Lib)] public static partial int GdipCreateFromHDC(nint hdc, out nint graphics);
    [LibraryImport(Lib)] public static partial int GdipDeleteGraphics(nint graphics);
    [LibraryImport(Lib)] public static partial int GdipSetSmoothingMode(nint graphics, int mode);
    [LibraryImport(Lib)] public static partial int GdipSetPixelOffsetMode(nint graphics, int mode);
    [LibraryImport(Lib)] public static partial int GdipSetTextRenderingHint(nint graphics, int hint);
    [LibraryImport(Lib)] public static partial int GdipSetClipRectI(nint graphics, int x, int y, int w, int h, int combine);
    [LibraryImport(Lib)] public static partial int GdipResetClip(nint graphics);

    [LibraryImport(Lib)] public static partial int GdipCreatePen1(uint argb, float width, int unit, out nint pen);
    [LibraryImport(Lib)] public static partial int GdipDeletePen(nint pen);
    [LibraryImport(Lib)] public static partial int GdipSetPenStartCap(nint pen, int cap);
    [LibraryImport(Lib)] public static partial int GdipSetPenEndCap(nint pen, int cap);
    [LibraryImport(Lib)] public static partial int GdipSetPenLineJoin(nint pen, int join);
    [LibraryImport(Lib)] public static partial int GdipSetPenDashStyle(nint pen, int style);

    [LibraryImport(Lib)] public static partial int GdipCreateSolidFill(uint argb, out nint brush);
    [LibraryImport(Lib)] public static partial int GdipDeleteBrush(nint brush);

    [LibraryImport(Lib)] public static partial int GdipDrawLine(nint graphics, nint pen, float x1, float y1, float x2, float y2);
    [LibraryImport(Lib)] public static partial int GdipDrawLines(nint graphics, nint pen, PointF* points, int count);
    [LibraryImport(Lib)] public static partial int GdipDrawRectangle(nint graphics, nint pen, float x, float y, float w, float h);
    [LibraryImport(Lib)] public static partial int GdipDrawEllipse(nint graphics, nint pen, float x, float y, float w, float h);
    [LibraryImport(Lib)] public static partial int GdipFillRectangle(nint graphics, nint brush, float x, float y, float w, float h);
    [LibraryImport(Lib)] public static partial int GdipFillEllipse(nint graphics, nint brush, float x, float y, float w, float h);
    [LibraryImport(Lib)] public static partial int GdipFillPolygon(nint graphics, nint brush, PointF* points, int count, int fillMode);

    [LibraryImport(Lib)] public static partial int GdipCreatePath(int fillMode, out nint path);
    [LibraryImport(Lib)] public static partial int GdipDeletePath(nint path);
    [LibraryImport(Lib)] public static partial int GdipAddPathArc(nint path, float x, float y, float w, float h, float start, float sweep);
    [LibraryImport(Lib)] public static partial int GdipClosePathFigure(nint path);
    [LibraryImport(Lib)] public static partial int GdipFillPath(nint graphics, nint brush, nint path);
    [LibraryImport(Lib)] public static partial int GdipDrawPath(nint graphics, nint pen, nint path);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf16)] public static partial int GdipCreateFontFamilyFromName(string name, nint collection, out nint family);
    [LibraryImport(Lib)] public static partial int GdipDeleteFontFamily(nint family);
    [LibraryImport(Lib)] public static partial int GdipCreateFont(nint family, float size, int style, int unit, out nint font);
    [LibraryImport(Lib)] public static partial int GdipDeleteFont(nint font);
    [LibraryImport(Lib)] public static partial int GdipCreateStringFormat(int flags, ushort language, out nint format);
    [LibraryImport(Lib)] public static partial int GdipDeleteStringFormat(nint format);
    [LibraryImport(Lib)] public static partial int GdipSetStringFormatAlign(nint format, int align);
    [LibraryImport(Lib)] public static partial int GdipSetStringFormatLineAlign(nint format, int align);
    [LibraryImport(Lib)] public static partial int GdipDrawString(nint graphics, char* text, int length, nint font, in RectF layout, nint format, nint brush);
    [LibraryImport(Lib)] public static partial int GdipMeasureString(nint graphics, char* text, int length, nint font, in RectF layout, nint format, out RectF bounds, out int codepointsFitted, out int linesFilled);
}
