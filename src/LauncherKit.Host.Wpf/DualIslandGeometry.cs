using System.Windows;
using System.Windows.Media;

namespace LauncherKit.Host.Wpf
{
    /// <summary>
    /// Shared layout dimensions and permanent dual-island clip geometry for
    /// fixed 1280x740 WebView2 composition windows framed inside a 12px outer bezel.
    /// </summary>
    public static class DualIslandGeometry
    {
        public const double WindowWidth = 1304;
        public const double WindowHeight = 764;
        public const double OuterMargin = 12;
        public const double OuterCornerRadius = 28;
        public const double WebViewWidth = 1280;
        public const double WebViewHeight = 740;
        public const double IslandCornerRadius = 16;

        public static readonly Rect LeftIslandRect = new(12, 12, 94, 716);
        public static readonly Rect StageIslandRect = new(116, 12, 1152, 716);

        /// <summary>
        /// Creates a frozen union geometry covering the left rail island and the main stage island.
        /// </summary>
        public static CombinedGeometry CreateIslandClipGeometry()
        {
            var leftIsland = new RectangleGeometry(LeftIslandRect, IslandCornerRadius, IslandCornerRadius);
            var stageIsland = new RectangleGeometry(StageIslandRect, IslandCornerRadius, IslandCornerRadius);
            leftIsland.Freeze();
            stageIsland.Freeze();

            var combined = new CombinedGeometry(GeometryCombineMode.Union, leftIsland, stageIsland);
            combined.Freeze();
            return combined;
        }
    }
}
