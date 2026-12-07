using System.Runtime.InteropServices;
using ClipNest.Core.Capture;
using ClipNest.Platform.Native;
using static ClipNest.Platform.Native.User32;

namespace ClipNest.Platform.Capture;

/// <summary>
/// Keyboard input for text annotations, with input methods (Chinese, Japanese, Korean...).
/// </summary>
/// <remarks>
/// WinUI 3 switches legacy IME support off on its UI thread (<c>ImmDisableLegacyIME</c>), so the capture overlay, a
/// plain Win32 window on that thread, never gets an input method: typing pinyin gives Latin letters. The switch is per
/// thread, so this invisible window lives on a thread of its own, where IMEs work as in any Win32 app. While a text
/// annotation is edited it holds the keyboard focus, shows the IME at the caret and posts what is typed to the overlay:
/// <see cref="WM_TEXT_CHAR"/> (wParam = UTF-16 unit) and <see cref="WM_TEXT_KEY"/> (wParam = virtual key, lParam = 1 on
/// auto-repeat).
/// </remarks>
internal sealed unsafe class ImeInputWindow
{
    public const uint WM_TEXT_CHAR = WM_APP + 0x40;
    public const uint WM_TEXT_KEY = WM_APP + 0x41;

    private const uint WM_PLACE = WM_APP + 1;
    private const uint WM_STOP = WM_APP + 2;
    private const int VK_PROCESSKEY = 0xE5;
    private const string ClassName = "ClipNest.ImeInput";

    private static ImeInputWindow? _shared;

    private nint _hwnd;
    private nint _target;
    private bool _loggedContext;

    private ImeInputWindow()
    {
        var ready = new ManualResetEventSlim();
        var thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "IME input" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
    }

    /// <summary>The process-wide instance (its thread starts on first use).</summary>
    public static ImeInputWindow Shared => _shared ??= new ImeInputWindow();

    public nint Handle => _hwnd;

    /// <summary>
    /// Puts the IME at <paramref name="caret"/> (screen pixels) and, when <paramref name="activate"/>, takes the keyboard
    /// so typing goes to <paramref name="target"/>.
    /// </summary>
    public void Place(nint target, PointI caret, int lineHeight, bool activate)
    {
        if (_hwnd == 0) return;
        Volatile.Write(ref _target, target);
        var xy = (nint)(uint)((caret.X & 0xFFFF) | (caret.Y << 16));
        PostMessageW(_hwnd, WM_PLACE, (nint)((Math.Max(1, lineHeight) << 1) | (activate ? 1 : 0)), xy);
    }

    /// <summary>Hides the window; the overlay takes the keyboard back itself.</summary>
    public void Stop()
    {
        if (_hwnd == 0) return;
        Volatile.Write(ref _target, 0);
        PostMessageW(_hwnd, WM_STOP, 0, 0);
    }

    private void Run(ManualResetEventSlim ready)
    {
        try
        {
            var hInstance = Kernel32.GetModuleHandleW(null);
            fixed (char* name = ClassName)
            {
                var wc = new WNDCLASSEXW
                {
                    cbSize = (uint)sizeof(WNDCLASSEXW),
                    lpfnWndProc = &WndProc,
                    hInstance = hInstance,
                    lpszClassName = name,
                };
                RegisterClassExW(in wc);
            }
            // Fully transparent and click-through: only the IME's own composition and candidate windows show.
            _hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_TRANSPARENT, ClassName, "ClipNest IME",
                WS_POPUP, 0, 0, 1, 1, 0, 0, hInstance, 0);
            if (_hwnd == 0) Log.Warn($"IME input window not created: {Marshal.GetLastPInvokeError()}");
            else SetLayeredWindowAttributes(_hwnd, 0, 0, LWA_ALPHA);
        }
        catch (Exception e)
        {
            Log.Error("IME input window", e);
        }
        finally
        {
            ready.Set();
        }
        if (_hwnd == 0) return;

        while (GetMessageW(out var msg, 0, 0, 0) > 0)
        {
            TranslateMessage(in msg);
            DispatchMessageW(in msg);
        }
    }

    private void OnPlace(nint wParam, nint lParam)
    {
        var x = (short)(lParam & 0xFFFF);
        var y = (short)((lParam >> 16) & 0xFFFF);
        var lineHeight = (int)(wParam >> 1);
        var activate = (wParam & 1) != 0;
        if (Volatile.Read(ref _target) == 0) return;

        SetWindowPos(_hwnd, HWND_TOPMOST, x, y, 1, 1, SWP_SHOWWINDOW | SWP_NOACTIVATE);
        if (activate && GetForegroundWindow() != _hwnd)
        {
            // Allowed: our process owns the foreground (the overlay).
            SetForegroundWindow(_hwnd);
            SetFocus(_hwnd);
        }

        var imc = Imm32.ImmGetContext(_hwnd);
        if (!_loggedContext)
        {
            _loggedContext = true;
            Log.Info(imc != 0 ? "IME input ready" : "IME input: no input context on this thread");
        }
        if (imc == 0) return;
        Imm32.ImmSetCompositionWindow(imc, new Imm32.COMPOSITIONFORM { dwStyle = Imm32.CFS_POINT, ptCurrentPos = new POINT { X = 0, Y = 0 } });
        Imm32.ImmSetCandidateWindow(imc, new Imm32.CANDIDATEFORM
        {
            dwIndex = 0,
            dwStyle = Imm32.CFS_CANDIDATEPOS,
            ptCurrentPos = new POINT { X = 0, Y = lineHeight },
        });
        Imm32.ImmReleaseContext(_hwnd, imc);
    }

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        var self = _shared;
        if (self is null || hwnd != self._hwnd) return DefWindowProcW(hwnd, msg, wParam, lParam);
        try
        {
            switch (msg)
            {
                case WM_PLACE:
                    self.OnPlace(wParam, lParam);
                    return 0;
                case WM_STOP:
                    ShowWindow(hwnd, SW_HIDE);
                    return 0;
                case WM_CHAR:
                {
                    var target = Volatile.Read(ref self._target);
                    if (target != 0) PostMessageW(target, WM_TEXT_CHAR, wParam, 0);
                    return 0;
                }
                case WM_KEYDOWN or WM_SYSKEYDOWN:
                {
                    // VK_PROCESSKEY: the IME is composing and keeps the key.
                    var target = Volatile.Read(ref self._target);
                    if (target != 0 && (int)wParam != VK_PROCESSKEY)
                        PostMessageW(target, WM_TEXT_KEY, wParam, (lParam & (1 << 30)) != 0 ? 1 : 0);
                    return 0;
                }
                case WM_CLOSE:
                    return 0; // Alt+F4 must not destroy the shared window
            }
        }
        catch (Exception e)
        {
            Log.Error("IME input window", e);
        }
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }
}
