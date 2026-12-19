using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace CommandExecutor.Services;

internal sealed class GlobalShortcut : IDisposable
{
    private const int ShortcutId = 1;
    private const int HotKeyMessage = 0x0312;
    private const uint NoRepeat = 0x4000;
    private readonly Action _show;
    private readonly HwndSource _source;

    public GlobalShortcut(Window window, string gesture, Action show)
    {
        var key = new KeyGestureConverter().ConvertFromInvariantString(gesture) as KeyGesture;
        if (key == null || key.Key == Key.None || key.Modifiers == ModifierKeys.None)
            throw new FormatException("Use a shortcut like Ctrl+Alt+J.");

        _show = show;
        var handle = new WindowInteropHelper(window).EnsureHandle();
        _source = HwndSource.FromHwnd(handle);
        // WPF ModifierKeys values match Win32 MOD_ALT, MOD_CONTROL, MOD_SHIFT and MOD_WIN.
        if (!RegisterHotKey(handle, ShortcutId, (uint)key.Modifiers | NoRepeat, KeyInterop.VirtualKeyFromKey(key.Key)))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        _source.AddHook(HandleMessage);
    }

    private nint HandleMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == HotKeyMessage && wParam == ShortcutId)
        {
            handled = true;
            _show();
        }
        return 0;
    }

    public void Dispose()
    {
        if (_source.IsDisposed) return;
        _source.RemoveHook(HandleMessage);
        UnregisterHotKey(_source.Handle, ShortcutId);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, int key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(nint hwnd, int id);
}
