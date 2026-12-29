using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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

        public void ShowNearCursor() =>
            TrayFlyoutHelper.ShowNearCursor(this, RootCard, CardTranslate);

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

        private void OnSourceInitialized(object sender, EventArgs e) =>
            TrayFlyoutHelper.ApplyToolWindowStyle(this);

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
    }
}
