using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using WinUIShot.Interop;
using WinUIShot.Models;

namespace WinUIShot.Services;

public sealed class HotkeyService : IDisposable
{
    private const int HotkeyId = 0x1001;

    private readonly IntPtr _hwnd;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly Func<Task> _onHotkeyAsync;

    private NativeMethods.WndProc? _newWndProc;
    private IntPtr _oldWndProc = IntPtr.Zero;
    private bool _subclassed;
    private bool _registered;

    public HotkeyService(IntPtr hwnd, DispatcherQueue dispatcherQueue, Func<Task> onHotkeyAsync)
    {
        _hwnd = hwnd;
        _dispatcherQueue = dispatcherQueue;
        _onHotkeyAsync = onHotkeyAsync;

        SubclassWindow();
    }

    public bool TryRegister(AppHotkey hotkey, out string error)
    {
        error = string.Empty;

        Unregister();

        bool ok = NativeMethods.RegisterHotKey(
            _hwnd,
            HotkeyId,
            hotkey.ToNativeModifiers(includeNoRepeat: true),
            (uint)hotkey.VirtualKeyValue);

        if (!ok)
        {
            int win32Error = Marshal.GetLastWin32Error();
            error = $"热键注册失败。可能是与系统或其他应用冲突。Win32Error={win32Error}";
            return false;
        }

        _registered = true;
        return true;
    }

    public void Unregister()
    {
        if (_registered)
        {
            NativeMethods.UnregisterHotKey(_hwnd, HotkeyId);
            _registered = false;
        }
    }

    private void SubclassWindow()
    {
        if (_subclassed)
            return;

        _newWndProc = WndProc;
        IntPtr newWndProcPtr = Marshal.GetFunctionPointerForDelegate(_newWndProc);

        _oldWndProc = NativeMethods.SetWindowLongPtr(
            _hwnd,
            NativeMethods.GWLP_WNDPROC,
            newWndProcPtr);

        _subclassed = true;
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            _dispatcherQueue.TryEnqueue(() =>
            {
                _ = _onHotkeyAsync();
            });

            return IntPtr.Zero;
        }

        return NativeMethods.CallWindowProc(_oldWndProc, hWnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        Unregister();

        if (_subclassed && _oldWndProc != IntPtr.Zero)
        {
            NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWLP_WNDPROC, _oldWndProc);
            _subclassed = false;
        }

        _newWndProc = null;
    }
}
