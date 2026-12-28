using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace LauncherKit.Host.Wpf
{
    /// <summary>
    /// Shared WPF / WebView2 composition helpers for dual-island launcher windows.
    /// </summary>
    public static class DualIslandWindowHelper
    {
        private const int WmNclButtonDown = 0x00A1;
        private const int HtCaption = 0x0002;
        private const double OverlayDimmerDurationMs = 200;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        /// <summary>
        /// Configures WebView2 default background transparency via environment variable.
        /// Must be called before <c>CoreWebView2Environment.CreateAsync</c>.
        /// </summary>
        public static void ConfigureWebView2DefaultBackgroundEnvironment()
        {
            Environment.SetEnvironmentVariable("WEBVIEW2_DEFAULT_BACKGROUND_COLOR", "00FFFFFF");
        }

        /// <summary>
        /// Permanently clips a WebView2 host element to the two rounded content islands
        /// so transparent bezel regions never render opaque backing pixels.
        /// </summary>
        public static void ApplyIslandClip(UIElement webView)
        {
            if (webView == null) return;
            webView.Clip = DualIslandGeometry.CreateIslandClipGeometry();
        }

        /// <summary>
        /// Fades a native modal dimmer layer over 200ms with cubic ease-out between 0.0 and 1.0
        /// (matching a #73000000 45% black overlay), ignoring duplicate state transitions.
        /// </summary>
        public static void AnimateOverlayDimmer(UIElement dimmer, bool active, ref bool? currentState)
        {
            if (dimmer == null || currentState == active) return;
            currentState = active;

            var animation = new DoubleAnimation
            {
                From = dimmer.Opacity,
                To = active ? 1.0 : 0.0,
                Duration = new Duration(TimeSpan.FromMilliseconds(OverlayDimmerDurationMs)),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            dimmer.BeginAnimation(UIElement.OpacityProperty, animation, HandoffBehavior.SnapshotAndReplace);
        }

        /// <summary>
        /// Initiates a native caption drag on the specified window.
        /// </summary>
        public static void BeginWindowDrag(Window window)
        {
            if (window == null) return;
            try
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;
                ReleaseCapture();
                SendMessage(hwnd, WmNclButtonDown, new IntPtr(HtCaption), IntPtr.Zero);
            }
            catch
            {
            }
        }

        /// <summary>
        /// Defensively loads and assigns <see cref="Window.Icon"/> from an existing icon file on disk.
        /// </summary>
        public static bool TryApplyWindowIcon(Window window, string iconPath, Action<string> log = null)
        {
            if (window == null || string.IsNullOrWhiteSpace(iconPath) || !File.Exists(iconPath))
                return false;

            try
            {
                var fullPath = Path.GetFullPath(iconPath);
                var frame = BitmapFrame.Create(
                    new Uri(fullPath, UriKind.Absolute),
                    BitmapCreateOptions.None,
                    BitmapCacheOption.OnLoad);
                frame.Freeze();
                window.Icon = frame;
                return true;
            }
            catch (Exception ex)
            {
                WriteLog(log, $"Failed to apply window icon '{iconPath}': {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Collects unreachable WebView2 RCW wrappers while the UI thread still exists
        /// to avoid Runtime 158 shutdown crashes (exit code 0xC0000409).
        /// Call only during full application exit after disposing the WebView control.
        /// </summary>
        public static void CollectWebView2OnExit()
        {
            GC.Collect();
        }

        private static void WriteLog(Action<string> log, string message)
        {
            if (log == null) return;
            try
            {
                log(message);
            }
            catch
            {
            }
        }
    }
}
