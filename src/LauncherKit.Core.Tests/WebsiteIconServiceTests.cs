using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LauncherKit.Core.Icons;
using Xunit;

namespace LauncherKit.Core.Tests
{
    public sealed class WebsiteIconServiceTests : IDisposable
    {
        private readonly string _tempRoot;
        private readonly string _iconsDir;
        private readonly WebsiteIconOptions _options;

        public WebsiteIconServiceTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "launcherkit-icons-" + Guid.NewGuid().ToString("N"));
            _iconsDir = Path.Combine(_tempRoot, "icons");
            Directory.CreateDirectory(_tempRoot);
            _options = new WebsiteIconOptions(_iconsDir, "https://toolicons.sample.local");
        }

        public void Dispose()
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }

        [Fact]
        public void NormalizeHttpUrl_PrependsHttpsAndRejectsInvalidSchemes()
        {
            Assert.Equal("https://example.com/", WebsiteIconService.NormalizeHttpUrl("example.com"));
            Assert.Equal("http://example.com/wiki", WebsiteIconService.NormalizeHttpUrl(" http://example.com/wiki "));
            Assert.Throws<ArgumentException>(() => WebsiteIconService.NormalizeHttpUrl(""));
            Assert.Throws<ArgumentException>(() => WebsiteIconService.NormalizeHttpUrl("ftp://example.com"));
            Assert.Throws<ArgumentException>(() => WebsiteIconService.NormalizeHttpUrl("file:///C:/secret.txt"));
        }

        [Fact]
        public void ExtractTitle_DecodesEntitiesCollapsesWhitespaceAndTruncates()
        {
            var html = "<html><head><title>  Sample   &amp;  Portal\n\tGuide  </title></head></html>";
            Assert.Equal("Sample & Portal Guide", WebsiteIconService.ExtractTitle(html));

            var longTitle = $"<title>{new string('A', 90)}</title>";
            Assert.Equal(60, WebsiteIconService.ExtractTitle(longTitle).Length);
            Assert.Equal("", WebsiteIconService.ExtractTitle("<html></html>"));
        }

        [Fact]
        public void ExtractIconCandidates_RanksTouchAndSizedIconsAboveFallbacks()
        {
            var html = """
                <html><head>
                  <link rel="mask-icon" href="/mask.svg" />
                  <link rel="shortcut icon" href="/small.ico" sizes="16x16" />
                  <link rel="icon" type="image/svg+xml" href="/logo.svg" />
                  <link rel="apple-touch-icon" sizes="180x180" href="/touch-180.png" />
                </head></html>
                """;

            var candidates = WebsiteIconService.ExtractIconCandidates(html, new Uri("https://docs.example.com/app/"));
            Assert.Equal("https://docs.example.com/touch-180.png", candidates[0].Uri.AbsoluteUri);
            Assert.Equal("html-link", candidates[0].Source);
            Assert.Contains(candidates, c => c.Uri.AbsoluteUri == "https://docs.example.com/logo.svg");
            Assert.DoesNotContain(candidates, c => c.Uri.AbsoluteUri == "https://docs.example.com/mask.svg");
            Assert.Contains(candidates, c => c.Uri.AbsoluteUri == "https://docs.example.com/favicon.ico" && c.Source == "root-favicon");
        }

        [Fact]
        public void DetectImageExtension_IdentifiesSupportedFormatsAndRejectsUnknownBytes()
        {
            Assert.Equal(".png", WebsiteIconService.DetectImageExtension([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]));
            Assert.Equal(".ico", WebsiteIconService.DetectImageExtension([0x00, 0x00, 0x01, 0x00, 0x01, 0x00]));
            Assert.Equal(".jpg", WebsiteIconService.DetectImageExtension([0xFF, 0xD8, 0xFF, 0xE0]));
            Assert.Equal(".webp", WebsiteIconService.DetectImageExtension(Encoding.ASCII.GetBytes("RIFF1234WEBP")));
            Assert.Equal(".gif", WebsiteIconService.DetectImageExtension(Encoding.ASCII.GetBytes("GIF89a")));
            Assert.Equal(".svg", WebsiteIconService.DetectImageExtension(Encoding.UTF8.GetBytes("  <svg xmlns='http://www.w3.org/2000/svg'></svg>")));
            Assert.Null(WebsiteIconService.DetectImageExtension(Encoding.UTF8.GetBytes("<html>not an image</html>")));
        }

        [Fact]
        public void ImportLocalIcon_BuildUrl_AndCleanupUnusedWorkInsideConfiguredDirectory()
        {
            var sourcePng = Path.Combine(_tempRoot, "sample.png");
            byte[] pngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00];
            File.WriteAllBytes(sourcePng, pngBytes);

            var badFile = Path.Combine(_tempRoot, "bad.txt");
            File.WriteAllText(badFile, "plain text");

            var service = new WebsiteIconService(_options);
            Assert.Throws<FileNotFoundException>(() => service.ImportLocalIcon(Path.Combine(_tempRoot, "missing.png")));
            Assert.Throws<InvalidOperationException>(() => service.ImportLocalIcon(badFile));

            var imported = service.ImportLocalIcon(sourcePng);
            Assert.True(File.Exists(imported.IconPath));
            Assert.True(service.IsPathInsideIconsDirectory(imported.IconPath));
            Assert.StartsWith("https://toolicons.sample.local/local-", imported.IconUrl, StringComparison.Ordinal);
            Assert.EndsWith(".png", imported.IconPath, StringComparison.OrdinalIgnoreCase);

            // External file outside icons dir gets imported automatically by BuildIconUrl.
            var externalUrl = service.BuildIconUrl(sourcePng);
            Assert.StartsWith("https://toolicons.sample.local/local-", externalUrl, StringComparison.Ordinal);

            // Unused icon inside icons dir is cleaned up; referenced icon and external files remain untouched.
            var unusedPath = Path.Combine(_iconsDir, "unused.png");
            File.WriteAllBytes(unusedPath, pngBytes);
            service.CleanupUnusedIconFiles([imported.IconPath], [imported.IconPath, unusedPath, sourcePng]);
            Assert.True(File.Exists(imported.IconPath));
            Assert.False(File.Exists(unusedPath));
            Assert.True(File.Exists(sourcePng));
        }

        [Fact]
        public async Task ProbeWebsiteAsync_ExtractsTitleDownloadsBestIconAndSavesAtomically()
        {
            byte[] pngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02];
            using var handler = new StubHandler((req, _) =>
            {
                if (req.RequestUri!.AbsolutePath == "/")
                {
                    var resp = new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(
                            "<html><head><title>Tool Site</title><link rel=\"icon\" href=\"/icon.png\"></head></html>",
                            Encoding.UTF8,
                            "text/html")
                    };
                    return Task.FromResult(resp);
                }

                if (req.RequestUri.AbsolutePath == "/icon.png")
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new ByteArrayContent(pngBytes)
                    });
                }

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            });
            using var client = new HttpClient(handler);
            var service = new WebsiteIconService(_options, client);

            var probed = await service.ProbeWebsiteAsync("tool.example.com");
            Assert.Equal("https://tool.example.com/", probed.NormalizedUrl);
            Assert.Equal("Tool Site", probed.SuggestedName);
            Assert.Equal("html-link", probed.Source);
            Assert.True(File.Exists(probed.IconPath));
            Assert.StartsWith("https://toolicons.sample.local/web-", probed.IconUrl, StringComparison.Ordinal);
        }

        private sealed class StubHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;

            public StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
            {
                _handler = handler;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                _handler(request, cancellationToken);
        }
    }
}
