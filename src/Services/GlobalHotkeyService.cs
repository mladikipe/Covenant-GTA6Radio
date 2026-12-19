using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace Covenant.Services;

public sealed class GlobalHotkeyService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int HotkeyId = 0xC07E;

    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_NOREPEAT = 0x4000;

    private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    private const int VK_SHIFT = 0x10;
    private const int VK_CONTROL = 0x11;
    private const int VK_MENU = 0x12;

    public const byte VK_PAUSE = 0x13;
    public const byte VK_PRIOR = 0x21; // Page Up
    public const byte VK_NEXT = 0x22;  // Page Down
    public const byte VK_END = 0x23;
    public const byte VK_HOME = 0x24;

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint uCode, uint uMapType);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    private HwndSource? _source;
    private IntPtr _hwnd = IntPtr.Zero;
    private IntPtr _hookId = IntPtr.Zero;
    private LowLevelKeyboardProc? _hookProc;
    private bool _registered;
    private uint _targetMods;
    private uint _targetVk;
    private DateTime _lastTrigger = DateTime.MinValue;

    public bool IsUsingFallbackHook => _hookId != IntPtr.Zero;
    public bool IsRegistered => _registered || _hookId != IntPtr.Zero;
    public event Action? HotkeyPressed;

    public bool Register(Window window, string hotkeyText)
    {
        Unregister();

        if (!TryParseHotkey(hotkeyText, out uint mods, out uint vk))
            return false;

        _targetMods = mods;
        _targetVk = vk;

        var helper = new WindowInteropHelper(window);
        _hwnd = helper.EnsureHandle();
        _source = HwndSource.FromHwnd(_hwnd);
        if (_source == null) return false;

        _source.AddHook(WndProc);
        _registered = RegisterHotKey(_hwnd, HotkeyId, mods | MOD_NOREPEAT, vk);

        // If RegisterHotKey failed (reserved by another app or overlay), install WH_KEYBOARD_LL fallback
        if (!_registered)
        {
            InstallLowLevelHook();
        }

        return IsRegistered;
    }

    private void InstallLowLevelHook()
    {
        try
        {
            _hookProc = HookCallback;
            using var curProcess = Process.GetCurrentProcess();
            using var curModule = curProcess.MainModule;
            var modHandle = curModule != null ? GetModuleHandle(curModule.ModuleName) : IntPtr.Zero;
            _hookId = SetWindowsHookEx(WH_KEYBOARD_LL, _hookProc, modHandle, 0);
        }
        catch { }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
        {
            uint vkCode = (uint)Marshal.ReadInt32(lParam);
            if (vkCode == _targetVk)
            {
                bool ctrlDown = (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0;
                bool shiftDown = (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0;
                bool altDown = (GetAsyncKeyState(VK_MENU) & 0x8000) != 0;

                bool needCtrl = (_targetMods & MOD_CONTROL) != 0;
                bool needShift = (_targetMods & MOD_SHIFT) != 0;
                bool needAlt = (_targetMods & MOD_ALT) != 0;

                if (ctrlDown == needCtrl && shiftDown == needShift && altDown == needAlt)
                {
                    RaiseDebounced();
                }
            }
        }
        return CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    private void RaiseDebounced()
    {
        var now = DateTime.UtcNow;
        if ((now - _lastTrigger).TotalMilliseconds < 280) return;
        _lastTrigger = now;
        HotkeyPressed?.Invoke();
    }

    public void Unregister()
    {
        try
        {
            if (_registered && _hwnd != IntPtr.Zero)
                UnregisterHotKey(_hwnd, HotkeyId);
            if (_source != null)
                _source.RemoveHook(WndProc);
            if (_hookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hookId);
                _hookId = IntPtr.Zero;
            }
        }
        catch { }
        _registered = false;
        _source = null;
        _hookProc = null;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            RaiseDebounced();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private static bool IsExtendedKey(byte vk) =>
        vk is VK_PRIOR or VK_NEXT or VK_END or VK_HOME;

    public static void SendVirtualKey(byte vk, IntPtr targetWindow = default)
    {
        try
        {
            if (targetWindow != IntPtr.Zero)
            {
                SetForegroundWindow(targetWindow);
                System.Threading.Thread.Sleep(90);
            }

            byte scan = (byte)MapVirtualKey(vk, 0);
            uint flags = IsExtendedKey(vk) ? KEYEVENTF_EXTENDEDKEY : 0;

            keybd_event(vk, scan, flags, UIntPtr.Zero);
            System.Threading.Thread.Sleep(55);
            keybd_event(vk, scan, flags | KEYEVENTF_KEYUP, UIntPtr.Zero);
        }
        catch { }
    }

    private static bool TryParseHotkey(string raw, out uint modifiers, out uint virtualKey)
    {
        modifiers = 0;
        virtualKey = 0;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var parts = raw.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Key? targetKey = null;

        foreach (var p in parts)
        {
            var token = p.ToLowerInvariant();
            if (token == "ctrl" || token == "control")
                modifiers |= MOD_CONTROL;
            else if (token == "shift")
                modifiers |= MOD_SHIFT;
            else if (token == "alt")
                modifiers |= MOD_ALT;
            else if (Enum.TryParse<Key>(p, ignoreCase: true, out var parsed))
                targetKey = parsed;
        }

        if (targetKey == null) return false;
        virtualKey = (uint)KeyInterop.VirtualKeyFromKey(targetKey.Value);
        return virtualKey != 0;
    }

    public void Dispose() => Unregister();
}
