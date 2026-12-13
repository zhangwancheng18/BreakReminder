using System;
using System.Runtime.InteropServices;
using System.Text;

namespace BreakReminder.Services
{
    public interface ISystemActivityProvider
    {
        double GetIdleSeconds();
        bool IsForegroundFullscreen();
    }

    public class WindowsActivityProvider : ISystemActivityProvider
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        private const uint MONITOR_DEFAULTTONEAREST = 2;

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetDesktopWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetShellWindow();

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr handle);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_BORDER_COLOR = 34;
        private const int DWMWCP_ROUND = 2;

        public static void ApplyModernWindowFrame(IntPtr hwnd, bool isDark)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int darkVal = isDark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkVal, sizeof(int));

                int round = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));

                // COLORREF is 0x00BBGGRR: Dark border #24324B -> 0x004B3224; Light border #CBD5E1 -> 0x00E1D5CB
                int borderColor = isDark ? 0x004B3224 : 0x00E1D5CB;
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref borderColor, sizeof(int));
            }
            catch
            {
                // Safe fallback on older Windows versions
            }
        }

        public double GetIdleSeconds()
        {
            LASTINPUTINFO info = new LASTINPUTINFO();
            info.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref info))
            {
                return 0.0;
            }

            uint nowTicks = unchecked((uint)Environment.TickCount);
            uint idleMs = unchecked(nowTicks - info.dwTime);
            return idleMs / 1000.0;
        }

        public bool IsForegroundFullscreen()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero)
                {
                    return false;
                }

                if (fg == GetDesktopWindow() || fg == GetShellWindow())
                {
                    return false;
                }

                StringBuilder cls = new StringBuilder(64);
                GetClassName(fg, cls, cls.Capacity);
                string className = cls.ToString();
                if (className == "Progman" || className == "WorkerW" || className == "Shell_TrayWnd")
                {
                    return false;
                }

                RECT winRect;
                if (!GetWindowRect(fg, out winRect))
                {
                    return false;
                }

                IntPtr mon = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
                if (mon == IntPtr.Zero)
                {
                    return false;
                }

                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (!GetMonitorInfo(mon, ref mi))
                {
                    return false;
                }

                int tolerance = 4;
                bool coversScreen =
                    winRect.Left <= mi.rcMonitor.Left + tolerance &&
                    winRect.Top <= mi.rcMonitor.Top + tolerance &&
                    winRect.Right >= mi.rcMonitor.Right - tolerance &&
                    winRect.Bottom >= mi.rcMonitor.Bottom - tolerance;

                return coversScreen;
            }
            catch
            {
                return false;
            }
        }
    }
}
