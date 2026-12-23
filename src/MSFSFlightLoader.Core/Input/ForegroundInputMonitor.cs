using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MSFSFlightLoader.Core.Input;

public sealed record ForegroundClickInfo(
    DateTimeOffset TimestampUtc,
    int ScreenX,
    int ScreenY,
    double NormX,
    double NormY,
    int WindowWidth,
    int WindowHeight);

/// <summary>
/// Non-intrusive Win32 low-level input observer that ONLY reports Ctrl+Enter (and optional clicks)
/// while FlightSimulator2024.exe is the active foreground window. Never intercepts or blocks input.
/// </summary>
public sealed class ForegroundInputMonitor : IDisposable
{
    private const int WhKeyboardLl = 13;
    private const int WhMouseLl = 14;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;
    private const int WmLButtonDown = 0x0201;
    private const int VkReturn = 0x0D;
    private const int VkControl = 0x11;
    private const int VkLControl = 0xA2;
    private const int VkRControl = 0xA3;

    private delegate IntPtr LowLevelProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public uint VkCode;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PointStruct
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MsLlHookStruct
    {
        public PointStruct Pt;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RectStruct
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MsgStruct
    {
        public IntPtr Hwnd;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public PointStruct Pt;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RectStruct lpRect);

    [DllImport("user32.dll")]
    private static extern int GetMessage(out MsgStruct lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    private const uint WmQuit = 0x0012;

    private readonly bool _observeMouseClicks;
    private readonly string _targetProcessName;
    private Thread? _hookThread;
    private uint _hookThreadId;
    private IntPtr _kbdHook;
    private IntPtr _mouseHook;
    private LowLevelProc? _kbdProc;
    private LowLevelProc? _mouseProc;
    private bool _lCtrlDown;
    private bool _rCtrlDown;
    private bool _disposed;

    public event Action<DateTimeOffset>? CtrlEnterObserved;
    public event Action<ForegroundClickInfo>? ForegroundLeftClickObserved;

    public ForegroundInputMonitor(bool observeMouseClicks = false, string targetProcessName = "FlightSimulator2024")
    {
        _observeMouseClicks = observeMouseClicks;
        _targetProcessName = targetProcessName;
    }

    public void Start()
    {
        if (_hookThread is not null)
        {
            return;
        }
        _hookThread = new Thread(HookThreadMain)
        {
            IsBackground = true,
            Name = "MSFSFlightLoader.InputHook"
        };
        _hookThread.Start();
    }

    private void HookThreadMain()
    {
        _hookThreadId = GetCurrentThreadId();
        _kbdProc = KeyboardCallback;
        _kbdHook = SetWindowsHookEx(WhKeyboardLl, _kbdProc, IntPtr.Zero, 0);

        if (_observeMouseClicks)
        {
            _mouseProc = MouseCallback;
            _mouseHook = SetWindowsHookEx(WhMouseLl, _mouseProc, IntPtr.Zero, 0);
        }

        while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0)
        {
            // Message pump required by WH_KEYBOARD_LL / WH_MOUSE_LL
        }

        if (_kbdHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_kbdHook);
            _kbdHook = IntPtr.Zero;
        }
        if (_mouseHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_mouseHook);
            _mouseHook = IntPtr.Zero;
        }
    }

    private IntPtr KeyboardCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var data = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
            bool isDown = wParam == (IntPtr)WmKeyDown || wParam == (IntPtr)WmSysKeyDown;
            bool isUp = wParam == (IntPtr)WmKeyUp || wParam == (IntPtr)WmSysKeyUp;

            if (data.VkCode == VkLControl)
            {
                if (isDown) _lCtrlDown = true;
                else if (isUp) _lCtrlDown = false;
            }
            else if (data.VkCode == VkRControl)
            {
                if (isDown) _rCtrlDown = true;
                else if (isUp) _rCtrlDown = false;
            }
            else if (isDown && data.VkCode == VkReturn)
            {
                bool ctrlPressed = _lCtrlDown || _rCtrlDown ||
                    (GetAsyncKeyState(VkControl) & 0x8000) != 0 ||
                    (GetAsyncKeyState(VkLControl) & 0x8000) != 0 ||
                    (GetAsyncKeyState(VkRControl) & 0x8000) != 0;

                if (ctrlPressed && IsTargetForeground(out _))
                {
                    CtrlEnterObserved?.Invoke(DateTimeOffset.UtcNow);
                }
            }
        }
        return CallNextHookEx(_kbdHook, nCode, wParam, lParam);
    }

    private IntPtr MouseCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && wParam == (IntPtr)WmLButtonDown)
        {
            var data = Marshal.PtrToStructure<MsLlHookStruct>(lParam);
            if (IsTargetForeground(out IntPtr hwnd) && GetWindowRect(hwnd, out RectStruct rect))
            {
                int w = Math.Max(1, rect.Right - rect.Left);
                int h = Math.Max(1, rect.Bottom - rect.Top);
                double nx = (data.Pt.X - rect.Left) / (double)w;
                double ny = (data.Pt.Y - rect.Top) / (double)h;
                if (nx is >= 0 and <= 1 && ny is >= 0 and <= 1)
                {
                    ForegroundLeftClickObserved?.Invoke(new ForegroundClickInfo(
                        DateTimeOffset.UtcNow, data.Pt.X, data.Pt.Y, nx, ny, w, h));
                }
            }
        }
        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private bool IsTargetForeground(out IntPtr hwnd)
    {
        hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0)
        {
            return false;
        }
        try
        {
            using var proc = Process.GetProcessById((int)pid);
            return string.Equals(proc.ProcessName, _targetProcessName, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        if (_hookThreadId != 0)
        {
            PostThreadMessage(_hookThreadId, WmQuit, IntPtr.Zero, IntPtr.Zero);
        }
    }
}
