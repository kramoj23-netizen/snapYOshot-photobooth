using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Booth.App;

/// <summary>
/// While the booth is full screen, swallows the keys that would take a guest out of it:
/// the Windows keys, Alt+Tab, Alt+Esc, Ctrl+Esc, Alt+F4 and the context-menu key.
/// Ctrl+Alt+Del and the touch edge swipes can't be blocked from an app: use the dedicated Windows account
/// settings in replica/kiosk-setup.md for those.
/// UNTESTED: written on Linux. Check on the booth laptop with a USB keyboard.
/// </summary>
public sealed class KioskKeyboard : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100, WM_SYSKEYDOWN = 0x0104;
    private const int VK_TAB = 0x09, VK_ESCAPE = 0x1B, VK_F4 = 0x73, VK_LWIN = 0x5B, VK_RWIN = 0x5C, VK_APPS = 0x5D, VK_CONTROL = 0x11;
    private const uint LLKHF_ALTDOWN = 0x20;

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode, scanCode, flags, time;
        public IntPtr dwExtraInfo;
    }

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    private readonly LowLevelKeyboardProc _proc; // kept alive for as long as the hook exists
    private IntPtr _hook;

    public KioskKeyboard()
    {
        _proc = Hook;
        using var module = Process.GetCurrentProcess().MainModule;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(module?.ModuleName), 0);
        if (_hook == IntPtr.Zero) Log.Warn($"Keyboard lock not installed (Win32 error {Marshal.GetLastWin32Error()}).");
        else Log.Info("Keyboard lock on.");
    }

    public int Blocked { get; private set; }

    private IntPtr Hook(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && (wParam == WM_KEYDOWN || wParam == WM_SYSKEYDOWN))
        {
            var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            bool alt = (k.flags & LLKHF_ALTDOWN) != 0;
            bool ctrl = (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0;
            bool block = k.vkCode is VK_LWIN or VK_RWIN or VK_APPS
                || (alt && k.vkCode is VK_TAB or VK_ESCAPE or VK_F4)
                || (ctrl && k.vkCode == VK_ESCAPE);
            if (block)
            {
                Blocked++;
                return 1;
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
            Log.Info("Keyboard lock off.");
        }
    }
}
