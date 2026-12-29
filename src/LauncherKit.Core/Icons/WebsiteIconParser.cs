using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace LauncherKit.Core.Icons
{
    public sealed partial class WebsiteIconService
    {
        private static readonly Regex TitleRegex = new(
            @"<title[^>]*>(.*?)</title>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex LinkTagRegex = new(
            @"<link\b([^>]*?)/?>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex AttrRegex = new(
            @"([a-zA-Z_:][-a-zA-Z0-9_:.]*)\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s""'=<>`]+))",
            RegexOptions.Compiled);

        private static readonly Regex SizesRegex = new(
            @"(\d+)\s*[x×]\s*(\d+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static string NormalizeHttpUrl(string rawUrl)
        {
            var trimmed = (rawUrl ?? "").Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
                throw new ArgumentException("请输入有效的网站地址（支持 http:// 或 https://）。", nameof(rawUrl));

            if (!trimmed.Contains("://", StringComparison.Ordinal))
                trimmed = "https://" + trimmed;

            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                string.IsNullOrWhiteSpace(uri.Host))
            {
                throw new ArgumentException("网站地址格式无效，请确认使用 http:// 或 https:// 协议。", nameof(rawUrl));
            }

            return uri.AbsoluteUri;
        }

        public static string ExtractTitle(string html)
        {
            if (string.IsNullOrWhiteSpace(html)) return "";
            var match = TitleRegex.Match(html);
            if (!match.Success) return "";

            var decoded = WebUtility.HtmlDecode(match.Groups[1].Value);
            var collapsed = Regex.Replace(decoded, @"\s+", " ").Trim();
            if (collapsed.Length > 60)
                collapsed = collapsed[..60].Trim();
            return collapsed;
        }

        public static List<(Uri Uri, int Score, string Source)> ExtractIconCandidates(string html, Uri baseUri)
        {
            var bestByUrl = new Dictionary<string, (Uri Uri, int Score, string Source, int Order)>(StringComparer.OrdinalIgnoreCase);
            int seq = 0;

            void AddCandidate(Uri candidateUri, int score, string source)
            {
                if (candidateUri == null || !candidateUri.IsAbsoluteUri) return;
                if (candidateUri.Scheme != Uri.UriSchemeHttp && candidateUri.Scheme != Uri.UriSchemeHttps) return;
                var key = candidateUri.AbsoluteUri;
                if (bestByUrl.TryGetValue(key, out var existing))
                {
                    if (score > existing.Score)
                        bestByUrl[key] = (candidateUri, score, source, existing.Order);
                }
                else
                {
                    bestByUrl[key] = (candidateUri, score, source, seq++);
                }
            }

            if (!string.IsNullOrWhiteSpace(html) && baseUri != null)
            {
                var nonMaskCandidates = new List<(Uri Uri, int Score)>();
                var maskCandidates = new List<(Uri Uri, int Score)>();

                foreach (Match linkMatch in LinkTagRegex.Matches(html))
                {
                    var attrsRaw = linkMatch.Groups[1].Value;
                    var attrs = ParseAttributes(attrsRaw);

                    if (!attrs.TryGetValue("rel", out var rel) || string.IsNullOrWhiteSpace(rel))
                        continue;

                    var relTokens = rel.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    bool isMaskIcon = relTokens.Any(t => string.Equals(t, "mask-icon", StringComparison.OrdinalIgnoreCase));
                    bool isAppleTouch = relTokens.Any(t => string.Equals(t, "apple-touch-icon", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(t, "apple-touch-icon-precomposed", StringComparison.OrdinalIgnoreCase));
                    bool isIcon = relTokens.Any(t => string.Equals(t, "icon", StringComparison.OrdinalIgnoreCase)
                        || (string.Equals(t, "shortcut", StringComparison.OrdinalIgnoreCase) && rel.Contains("icon", StringComparison.OrdinalIgnoreCase)));

                    if (!isAppleTouch && !isIcon && !isMaskIcon)
                        continue;

                    if (!attrs.TryGetValue("href", out var href) || string.IsNullOrWhiteSpace(href))
                        continue;

                    if (!Uri.TryCreate(baseUri, href.Trim(), out var resolved))
                        continue;
                    if (resolved.Scheme != Uri.UriSchemeHttp && resolved.Scheme != Uri.UriSchemeHttps)
                        continue;

                    int score = isAppleTouch ? 100 : (isIcon ? 60 : 20);
                    if (attrs.TryGetValue("sizes", out var sizes) && !string.IsNullOrWhiteSpace(sizes))
                    {
                        int maxDim = 0;
                        foreach (Match sizeMatch in SizesRegex.Matches(sizes))
                        {
                            if (int.TryParse(sizeMatch.Groups[1].Value, out var w) &&
                                int.TryParse(sizeMatch.Groups[2].Value, out var h))
                            {
                                maxDim = Math.Max(maxDim, Math.Max(w, h));
                            }
                        }
                        if (maxDim > 0)
                            score += Math.Min(maxDim, 256);
                    }

                    bool isSvg = (attrs.TryGetValue("type", out var mimeType) &&
                                  mimeType.Contains("svg", StringComparison.OrdinalIgnoreCase)) ||
                                 resolved.AbsolutePath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase);
                    if (isSvg)
                        score += 40;

                    if (isMaskIcon && !isAppleTouch && !isIcon)
                        maskCandidates.Add((resolved, score));
                    else
                        nonMaskCandidates.Add((resolved, score));
                }

                var htmlPicked = nonMaskCandidates.Count > 0 ? nonMaskCandidates : maskCandidates;
                foreach (var (u, score) in htmlPicked)
                    AddCandidate(u, score, "html-link");
            }

            if (baseUri != null && baseUri.IsAbsoluteUri)
            {
                var rootBase = new Uri($"{baseUri.Scheme}://{baseUri.Authority}/");
                AddCandidate(new Uri(rootBase, "apple-touch-icon.png"), 50, "root-favicon");
                AddCandidate(new Uri(rootBase, "favicon.png"), 45, "root-favicon");
                AddCandidate(new Uri(rootBase, "favicon.svg"), 40, "root-favicon");
                AddCandidate(new Uri(rootBase, "favicon.ico"), 35, "root-favicon");
            }

            return bestByUrl.Values
                .OrderByDescending(x => x.Score)
                .ThenBy(x => x.Order)
                .Select(x => (x.Uri, x.Score, x.Source))
                .ToList();
        }

        private static Dictionary<string, string> ParseAttributes(string attrsRaw)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in AttrRegex.Matches(attrsRaw ?? ""))
            {
                var key = m.Groups[1].Value;
                var val = m.Groups[2].Success ? m.Groups[2].Value
                    : m.Groups[3].Success ? m.Groups[3].Value
                    : m.Groups[4].Value;
                dict[key] = WebUtility.HtmlDecode(val);
            }
            return dict;
        }

        public static string DetectImageExtension(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length >= 8 &&
                bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47 &&
                bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
            {
                return ".png";
            }

            if (bytes.Length >= 4 &&
                bytes[0] == 0x00 && bytes[1] == 0x00 && bytes[2] == 0x01 && bytes[3] == 0x00)
            {
                return ".ico";
            }

            if (bytes.Length >= 3 &&
                bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            {
                return ".jpg";
            }

            if (bytes.Length >= 12 &&
                bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F' &&
                bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P')
            {
                return ".webp";
            }

            if (bytes.Length >= 6 &&
                bytes[0] == (byte)'G' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' &&
                bytes[3] == (byte)'8' && (bytes[4] == (byte)'7' || bytes[4] == (byte)'9') && bytes[5] == (byte)'a')
            {
                return ".gif";
            }

            if (bytes.Length >= 4)
            {
                var sampleLen = Math.Min(bytes.Length, 512);
                var head = Encoding.UTF8.GetString(bytes[..sampleLen]).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
                if (head.StartsWith("<svg", StringComparison.OrdinalIgnoreCase) ||
                    (head.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) &&
                     head.Contains("<svg", StringComparison.OrdinalIgnoreCase)))
                {
                    return ".svg";
                }
            }

            return null;
        }
    }
}
