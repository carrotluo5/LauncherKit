using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace LauncherKit.Host.Wpf
{
    /// <summary>
    /// Shared Win32 helpers for DPI-aware tray context flyout positioning,
    /// monitor work-area clamping, and Alt-Tab suppression.
    /// </summary>
    public static class TrayFlyoutHelper
    {
        private const int GwlExStyle = -20;
        private const int WsExToolWindow = 0x00000080;
        private const uint MonitorDefaultToNearest = 2;
        private const int MdtEffectiveDpi = 0;
        private const uint SwpNoSize = 0x0001;
        private const uint SwpNoActivate = 0x0010;
        private static readonly IntPtr HwndTopmost = new(-1);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeRect Monitor;
            public NativeRect Work;
            public uint Flags;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetCursorPos(out NativePoint lpPoint);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLongW(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtrW(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLongW(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtrW(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(NativePoint pt, uint dwFlags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MonitorInfo lpmi);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(
            IntPtr hWnd,
            IntPtr hWndInsertAfter,
            int x,
            int y,
            int cx,
            int cy,
            uint uFlags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        public static void ApplyToolWindowStyle(Window window)
        {
            if (window == null) throw new ArgumentNullException(nameof(window));
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;

            if (IntPtr.Size == 8)
            {
                var style = GetWindowLongPtrW(hwnd, GwlExStyle).ToInt64();
                SetWindowLongPtrW(hwnd, GwlExStyle, new IntPtr(style | WsExToolWindow));
            }
            else
            {
                var style = GetWindowLongW(hwnd, GwlExStyle);
                SetWindowLongW(hwnd, GwlExStyle, style | WsExToolWindow);
            }
        }

        public static void ShowNearCursor(
            Window window,
            UIElement animatedRoot,
            TranslateTransform translateTransform,
            int edgeMarginPx = 4)
        {
            if (window == null) throw new ArgumentNullException(nameof(window));
            if (animatedRoot == null) throw new ArgumentNullException(nameof(animatedRoot));
            if (translateTransform == null) throw new ArgumentNullException(nameof(translateTransform));

            GetCursorPos(out var cursor);
            var scale = GetScaleFactor(cursor);

            animatedRoot.BeginAnimation(UIElement.OpacityProperty, null);
            translateTransform.BeginAnimation(TranslateTransform.YProperty, null);
            animatedRoot.Opacity = 0;
            translateTransform.Y = 6;

            if (!window.IsVisible)
            {
                window.Left = -32000;
                window.Top = -32000;
                window.Show();
            }

            window.UpdateLayout();

            var widthPx = Math.Max(1, (int)Math.Ceiling(window.ActualWidth * scale));
            var heightPx = Math.Max(1, (int)Math.Ceiling(window.ActualHeight * scale));

            var targetX = cursor.X - (widthPx / 2);
            var targetY = cursor.Y - heightPx + 8;

            if (TryGetMonitorWorkArea(cursor, out var work))
            {
                var minX = work.Left + edgeMarginPx;
                var maxX = Math.Max(minX, work.Right - widthPx - edgeMarginPx);
                var minY = work.Top + edgeMarginPx;
                var maxY = Math.Max(minY, work.Bottom - heightPx - edgeMarginPx);

                if (targetY < minY)
                    targetY = cursor.Y - 8;

                targetX = Math.Clamp(targetX, minX, maxX);
                targetY = Math.Clamp(targetY, minY, maxY);
            }

            var hwnd = new WindowInteropHelper(window).EnsureHandle();
            SetWindowPos(hwnd, HwndTopmost, targetX, targetY, 0, 0, SwpNoSize | SwpNoActivate);
            SetForegroundWindow(hwnd);
            window.Activate();

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease };
            var slide = new DoubleAnimation(6, 0, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease };
            animatedRoot.BeginAnimation(UIElement.OpacityProperty, fade);
            translateTransform.BeginAnimation(TranslateTransform.YProperty, slide);
        }

        private static bool TryGetMonitorWorkArea(NativePoint point, out NativeRect workArea)
        {
            workArea = default;
            var monitor = MonitorFromPoint(point, MonitorDefaultToNearest);
            if (monitor == IntPtr.Zero) return false;

            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfoW(monitor, ref info)) return false;

            workArea = info.Work;
            return true;
        }

        private static double GetScaleFactor(NativePoint point)
        {
            try
            {
                var monitor = MonitorFromPoint(point, MonitorDefaultToNearest);
                if (monitor != IntPtr.Zero &&
                    GetDpiForMonitor(monitor, MdtEffectiveDpi, out var dpiX, out _) == 0 &&
                    dpiX > 0)
                {
                    return dpiX / 96.0;
                }
            }
            catch
            {
            }

            return 1.0;
        }
    }
}
