using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace LauncherKit.Host.Wpf
{
    /// <summary>
    /// Describes a single row or separator rendered by <see cref="TrayMenuWindow"/>.
    /// </summary>
    public sealed record TrayMenuItemSpec(
        string Id,
        string Label,
        bool IsSeparator = false,
        bool IsDanger = false,
        bool IsEnabled = true);

    /// <summary>
    /// Reusable dark WPF tray context flyout with DPI-aware screen-edge clamping,
    /// WS_EX_TOOLWINDOW Alt-Tab hiding, deactivate auto-close, and Escape dismissal.
    /// </summary>
    public partial class TrayMenuWindow : Window
    {
        private const int GwlExStyle = -20;
        private const int WsExToolWindow = 0x00000080;
        private const uint MonitorDefaultToNearest = 2;
        private const int MdtEffectiveDpi = 0;
        private const uint SwpNoSize = 0x0001;
        private const uint SwpNoActivate = 0x0010;
        private const int EdgeMarginPx = 4;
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

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtrW(IntPtr hWnd, int nIndex);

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

        private readonly Action<string> _onItemSelected;
        private readonly Style _itemStyle;
        private readonly Style _dangerItemStyle;
        private bool _allowClose;

        public TrayMenuWindow(
            IReadOnlyList<TrayMenuItemSpec> items,
            Action<string> onItemSelected,
            string headerTitle = null,
            string headerVersion = null,
            string headerBadge = null,
            string headerIconPath = null)
        {
            InitializeComponent();

            _onItemSelected = onItemSelected;
            _itemStyle = (Style)FindResource("TrayMenuItemStyle");
            _dangerItemStyle = (Style)FindResource("TrayDangerItemStyle");

            SetHeader(headerTitle, headerVersion, headerBadge, headerIconPath);
            SetItems(items);

            SourceInitialized += OnSourceInitialized;
            Deactivated += (_, _) => HideMenu();
            PreviewKeyDown += OnPreviewKeyDown;
            Closing += OnClosing;
        }

        public void SetHeader(
            string title = null,
            string version = null,
            string badge = null,
            string iconPath = null)
        {
            var hasIcon = ApplyHeaderIcon(iconPath);
            var hasTitle = !string.IsNullOrWhiteSpace(title);
            var hasVersion = !string.IsNullOrWhiteSpace(version);
            var hasBadge = !string.IsNullOrWhiteSpace(badge);

            HeaderTitleText.Text = hasTitle ? title : string.Empty;
            HeaderTitleText.Visibility = hasTitle ? Visibility.Visible : Visibility.Collapsed;

            HeaderVersionText.Text = hasVersion ? FormatVersion(version) : string.Empty;
            HeaderVersionText.Margin = hasTitle ? new Thickness(6, 1, 0, 0) : new Thickness(0, 1, 0, 0);
            HeaderVersionText.Visibility = hasVersion ? Visibility.Visible : Visibility.Collapsed;

            HeaderBadgeText.Text = hasBadge ? badge : string.Empty;
            HeaderBadge.Visibility = hasBadge ? Visibility.Visible : Visibility.Collapsed;

            var showHeader = hasIcon || hasTitle || hasVersion || hasBadge;
            HeaderPanel.Visibility = showHeader ? Visibility.Visible : Visibility.Collapsed;
            UpdateHeaderSeparatorVisibility();
        }

        public void SetItems(IReadOnlyList<TrayMenuItemSpec> items)
        {
            ItemsPanel.Children.Clear();

            if (items != null)
            {
                var previousWasButton = false;
                foreach (var item in items)
                {
                    if (item == null) continue;

                    if (item.IsSeparator)
                    {
                        ItemsPanel.Children.Add(new Border
                        {
                            Height = 1,
                            Background = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)),
                            Margin = new Thickness(6, 4, 6, 4)
                        });
                        previousWasButton = false;
                        continue;
                    }

                    var itemId = item.Id;
                    var button = new Button
                    {
                        Style = item.IsDanger ? _dangerItemStyle : _itemStyle,
                        IsEnabled = item.IsEnabled,
                        Margin = previousWasButton ? new Thickness(0, 2, 0, 0) : new Thickness(0),
                        Content = new TextBlock
                        {
                            Text = item.Label ?? string.Empty,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    };
                    button.Click += (_, _) =>
                    {
                        HideMenu();
                        _onItemSelected?.Invoke(itemId);
                    };

                    ItemsPanel.Children.Add(button);
                    previousWasButton = true;
                }
            }

            UpdateHeaderSeparatorVisibility();
        }

        public void ShowNearCursor()
        {
            GetCursorPos(out var cursor);
            var scale = GetScaleFactor(cursor);

            RootCard.BeginAnimation(OpacityProperty, null);
            CardTranslate.BeginAnimation(TranslateTransform.YProperty, null);
            RootCard.Opacity = 0;
            CardTranslate.Y = 6;

            if (!IsVisible)
            {
                Left = -32000;
                Top = -32000;
                Show();
            }

            UpdateLayout();

            var widthPx = Math.Max(1, (int)Math.Ceiling(ActualWidth * scale));
            var heightPx = Math.Max(1, (int)Math.Ceiling(ActualHeight * scale));

            var targetX = cursor.X - (widthPx / 2);
            var targetY = cursor.Y - heightPx + 8;

            if (TryGetMonitorWorkArea(cursor, out var work))
            {
                var minX = work.Left + EdgeMarginPx;
                var maxX = Math.Max(minX, work.Right - widthPx - EdgeMarginPx);
                var minY = work.Top + EdgeMarginPx;
                var maxY = Math.Max(minY, work.Bottom - heightPx - EdgeMarginPx);

                if (targetY < minY)
                    targetY = cursor.Y - 8;

                targetX = Math.Clamp(targetX, minX, maxX);
                targetY = Math.Clamp(targetY, minY, maxY);
            }

            var hwnd = new WindowInteropHelper(this).EnsureHandle();
            SetWindowPos(hwnd, HwndTopmost, targetX, targetY, 0, 0, SwpNoSize | SwpNoActivate);
            SetForegroundWindow(hwnd);
            Activate();

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease };
            var slide = new DoubleAnimation(6, 0, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease };
            RootCard.BeginAnimation(OpacityProperty, fade);
            CardTranslate.BeginAnimation(TranslateTransform.YProperty, slide);
        }

        public void ShowNearCursor(
            IReadOnlyList<TrayMenuItemSpec> items,
            string headerTitle = null,
            string headerVersion = null,
            string headerBadge = null,
            string headerIconPath = null)
        {
            if (headerTitle != null || headerVersion != null || headerBadge != null || headerIconPath != null)
                SetHeader(headerTitle, headerVersion, headerBadge, headerIconPath);

            SetItems(items);
            ShowNearCursor();
        }

        public void HideMenu()
        {
            if (IsVisible)
                Hide();
        }

        public void ForceClose()
        {
            _allowClose = true;
            Close();
        }

        private bool ApplyHeaderIcon(string iconPath)
        {
            if (string.IsNullOrWhiteSpace(iconPath) || !File.Exists(iconPath))
            {
                HeaderIconImage.Source = null;
                HeaderIconImage.Visibility = Visibility.Collapsed;
                return false;
            }

            try
            {
                var fullPath = Path.GetFullPath(iconPath);
                var frame = BitmapFrame.Create(
                    new Uri(fullPath, UriKind.Absolute),
                    BitmapCreateOptions.None,
                    BitmapCacheOption.OnLoad);
                frame.Freeze();
                HeaderIconImage.Source = frame;
                HeaderIconImage.Visibility = Visibility.Visible;
                return true;
            }
            catch
            {
                HeaderIconImage.Source = null;
                HeaderIconImage.Visibility = Visibility.Collapsed;
                return false;
            }
        }

        private void UpdateHeaderSeparatorVisibility()
        {
            HeaderSeparator.Visibility =
                HeaderPanel.Visibility == Visibility.Visible && ItemsPanel.Children.Count > 0
                    ? Visibility.Visible
                    : Visibility.Collapsed;
        }

        private static string FormatVersion(string version)
        {
            var trimmed = version.Trim();
            return trimmed.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? trimmed : $"v{trimmed}";
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            var style = GetWindowLongPtrW(hwnd, GwlExStyle).ToInt64();
            SetWindowLongPtrW(hwnd, GwlExStyle, new IntPtr(style | WsExToolWindow));
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                HideMenu();
            }
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            if (_allowClose) return;
            e.Cancel = true;
            Hide();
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
