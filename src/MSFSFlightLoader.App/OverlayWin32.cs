using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace MSFSFlightLoader.App;

internal static class OverlayWin32
{
    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x00000020L;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExNoActivate = 0x08000000L;

    private const int SwShowNoActivate = 4;
    private const int SwHide = 0;

    private static readonly IntPtr HwndTopMost = new(-1);
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    private const uint MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct RectStruct
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfoStruct
    {
        public int CbSize;
        public RectStruct RcMonitor;
        public RectStruct RcWork;
        public uint DwFlags;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfoStruct lpmi);

    public static void ApplyClickThroughNoActivate(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }
        long exStyle = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        exStyle |= WsExTransparent | WsExToolWindow | WsExNoActivate;
        SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(exStyle));
    }

    public static void ShowTopMostNoActivate(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }
        ShowWindow(hwnd, SwShowNoActivate);
        SetWindowPos(hwnd, HwndTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow);
    }

    public static void HideNoActivate(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }
        ShowWindow(hwnd, SwHide);
    }

    /// <summary>
    /// Positions the overlay centered at the top of the monitor hosting MSFS 2024 (or primary monitor fallback),
    /// respecting Per-Monitor V2 DPI scaling.
    /// </summary>
    public static void PositionTopCenterForSim(Window window, double topMarginDip = 18.0)
    {
        IntPtr simHwnd = FindSimulatorWindow();
        IntPtr refHwnd = simHwnd != IntPtr.Zero ? simHwnd : new WindowInteropHelper(window).Handle;
        IntPtr monitor = MonitorFromWindow(refHwnd, MonitorDefaultToNearest);

        var mi = new MonitorInfoStruct { CbSize = Marshal.SizeOf<MonitorInfoStruct>() };
        if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref mi))
        {
            DpiScale dpi = VisualTreeHelper.GetDpi(window);
            double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
            double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

            double monLeftDip = mi.RcMonitor.Left / scaleX;
            double monTopDip = mi.RcMonitor.Top / scaleY;
            double monWidthDip = (mi.RcMonitor.Right - mi.RcMonitor.Left) / scaleX;
            double winWidth = window.ActualWidth > 0 ? window.ActualWidth : window.Width;

            window.Left = monLeftDip + Math.Max(0, (monWidthDip - winWidth) / 2.0);
            window.Top = monTopDip + topMarginDip;
            return;
        }

        double fallbackWidth = window.ActualWidth > 0 ? window.ActualWidth : window.Width;
        window.Left = Math.Max(0, (SystemParameters.PrimaryScreenWidth - fallbackWidth) / 2.0);
        window.Top = topMarginDip;
    }

    private static IntPtr FindSimulatorWindow()
    {
        try
        {
            foreach (var proc in Process.GetProcessesByName("FlightSimulator2024"))
            {
                using (proc)
                {
                    if (proc.MainWindowHandle != IntPtr.Zero)
                    {
                        return proc.MainWindowHandle;
                    }
                }
            }
        }
        catch
        {
            // ignore process lookup race
        }
        return IntPtr.Zero;
    }
}
