using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace ClipNest.Platform;

/// <summary>
/// Fetches a page's title (og:title or &lt;title&gt;) reading at most 256 KB. Only public internet hosts are visited:
/// links to this computer, the local network or an intranet name are skipped, also after a redirect.
/// </summary>
public sealed partial class LinkTitleFetcher : IDisposable
{
    private const int MaxBytes = 256 * 1024;
    private const int MaxRedirects = 5;

    private readonly HttpClient _http;

    static LinkTitleFetcher() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public LinkTitleFetcher()
    {
        _http = new HttpClient(new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            AllowAutoRedirect = false, // followed by hand so every hop is checked (IsPublicHost)
            ConnectTimeout = TimeSpan.FromSeconds(4),
        })
        {
            Timeout = TimeSpan.FromSeconds(6),
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) ClipNest/" + (typeof(LinkTitleFetcher).Assembly.GetName().Version?.ToString(3) ?? "1"));
        _http.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml");
    }

    public async Task<string?> FetchAsync(string url, CancellationToken cancel = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) return null;
        try
        {
            HttpResponseMessage? response = null;
            for (var hop = 0; ; hop++)
            {
                if (!await ResolvesToPublicAsync(uri, cancel)) return null;
                response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancel);
                if ((int)response.StatusCode is not (>= 300 and < 400) || response.Headers.Location is not { } location) break;
                response.Dispose();
                if (hop >= MaxRedirects || !Uri.TryCreate(uri, location, out var next) || next.Scheme is not ("http" or "https")) return null;
                uri = next;
            }
            using var _ = response;
            if (!response.IsSuccessStatusCode) return null;
            if (response.Content.Headers.ContentType?.MediaType is { } type && !type.Contains("html", StringComparison.OrdinalIgnoreCase)) return null;

            await using var stream = await response.Content.ReadAsStreamAsync(cancel);
            var buffer = new byte[MaxBytes];
            var total = 0;
            int read;
            while (total < MaxBytes && (read = await stream.ReadAsync(buffer.AsMemory(total, MaxBytes - total), cancel)) > 0) total += read;

            var encoding = PickEncoding(response.Content.Headers.ContentType?.CharSet, buffer.AsSpan(0, Math.Min(total, 4096)));
            return ExtractTitle(encoding.GetString(buffer, 0, total));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The host is public and so is every address it resolves to (a public name can point into the LAN).</summary>
    private static async Task<bool> ResolvesToPublicAsync(Uri uri, CancellationToken cancel)
    {
        if (!IsPublicHost(uri.IdnHost)) return false;
        if (uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6) return true; // checked above
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(uri.IdnHost, cancel);
            return addresses.Length > 0 && addresses.All(IsPublicAddress);
        }
        catch (SocketException)
        {
            return false;
        }
    }

    /// <summary>
    /// False for hosts that are not on the public internet: localhost, IP literals in loopback, private, link-local,
    /// CGNAT, multicast or reserved ranges, single-label intranet names ("intranet", "nas") and local-only suffixes
    /// (.local, .localhost, .internal, .lan, .home.arpa, .intranet, .corp).
    /// </summary>
    public static bool IsPublicHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host)) return false;
        host = host.Trim().TrimEnd('.').ToLowerInvariant();
        if (host.StartsWith('[') && host.EndsWith(']')) host = host[1..^1];
        if (IPAddress.TryParse(host, out var ip)) return IsPublicAddress(ip);
        if (host.Length == 0 || !host.Contains('.')) return false; // "localhost", "intranet", "nas"
        foreach (var suffix in LocalSuffixes)
            if (host == suffix[1..] || host.EndsWith(suffix, StringComparison.Ordinal)) return false;
        return true;
    }

    private static readonly string[] LocalSuffixes = [".localhost", ".local", ".internal", ".lan", ".home.arpa", ".intranet", ".corp", ".localdomain"];

    /// <summary>False for loopback, private, link-local, CGNAT, unique-local, multicast and unspecified/reserved addresses.</summary>
    public static bool IsPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return false;
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            Span<byte> b = stackalloc byte[4];
            address.TryWriteBytes(b, out _);
            return !(b[0] == 0                                   // 0.0.0.0/8 "this network"
                || b[0] == 10                                    // 10.0.0.0/8
                || b[0] == 127                                   // loopback
                || b[0] == 100 && (b[1] & 0xC0) == 64            // 100.64.0.0/10 carrier-grade NAT
                || b[0] == 169 && b[1] == 254                    // link-local
                || b[0] == 172 && (b[1] & 0xF0) == 16            // 172.16.0.0/12
                || b[0] == 192 && b[1] == 168                    // 192.168.0.0/16
                || b[0] == 192 && b[1] == 0 && b[2] == 0         // 192.0.0.0/24 protocol assignments
                || b[0] == 198 && (b[1] & 0xFE) == 18            // 198.18.0.0/15 benchmarking
                || b[0] >= 224);                                 // multicast, reserved, broadcast
        }
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.Equals(IPAddress.IPv6None) || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast) return false;
            Span<byte> b = stackalloc byte[16];
            address.TryWriteBytes(b, out _);
            if ((b[0] & 0xFE) == 0xFC) return false; // fc00::/7 unique local
            return true;
        }
        return false;
    }

    internal static string? ExtractTitle(string html)
    {
        var m = OgTitle().Match(html);
        if (!m.Success) m = OgTitleReversed().Match(html);
        if (!m.Success) m = TitleTag().Match(html);
        if (!m.Success) return null;
        var title = WebUtility.HtmlDecode(m.Groups["t"].Value);
        title = Whitespace().Replace(title, " ").Trim();
        if (title.Length == 0) return null;
        return title.Length > 200 ? title[..200] + "…" : title;
    }

    private static Encoding PickEncoding(string? headerCharset, ReadOnlySpan<byte> head)
    {
        var name = headerCharset;
        if (string.IsNullOrEmpty(name))
        {
            var m = MetaCharset().Match(Encoding.ASCII.GetString(head));
            if (m.Success) name = m.Groups["c"].Value;
        }
        try
        {
            return string.IsNullOrEmpty(name) ? Encoding.UTF8 : Encoding.GetEncoding(name.Trim('"', '\''));
        }
        catch (ArgumentException)
        {
            return Encoding.UTF8;
        }
    }

    [GeneratedRegex("""<meta[^>]+property\s*=\s*["']og:title["'][^>]*content\s*=\s*["'](?<t>[^"']*)["']""", RegexOptions.IgnoreCase)]
    private static partial Regex OgTitle();

    [GeneratedRegex("""<meta[^>]+content\s*=\s*["'](?<t>[^"']*)["'][^>]*property\s*=\s*["']og:title["']""", RegexOptions.IgnoreCase)]
    private static partial Regex OgTitleReversed();

    [GeneratedRegex(@"<title[^>]*>(?<t>[\s\S]*?)</title>", RegexOptions.IgnoreCase)]
    private static partial Regex TitleTag();

    [GeneratedRegex("""<meta[^>]+charset\s*=\s*["']?(?<c>[\w\-]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex MetaCharset();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    public void Dispose() => _http.Dispose();
}
