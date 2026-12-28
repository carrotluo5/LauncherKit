namespace LauncherKit.Core.Icons
{
    public sealed record WebsiteIconOptions(string IconDirectory, string VirtualHostUrlPrefix);

    public sealed class WebsiteIconProbeResult
    {
        public string NormalizedUrl { get; set; } = "";
        public string SuggestedName { get; set; } = "";
        public string IconUrl { get; set; } = "";
        public string IconPath { get; set; } = "";
        public string Source { get; set; } = "none";
    }

    public sealed class WebsiteIconImportResult
    {
        public string IconPath { get; set; } = "";
        public string IconUrl { get; set; } = "";
    }
}
