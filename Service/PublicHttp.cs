using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using ShiroBot.SDK.Abstractions;

namespace ShiroBot.Plugin.GithubView.Service;

/// <summary>
/// 下载 README / 评论里图片专用的 HTTP 策略：图片地址来自任意仓库的 Markdown，不可信，只允许访问公网地址。
/// <list type="bullet">
/// <item>每次建立连接时由本地解析域名并核验全部地址是公网地址，再直接连接核验过的 IP，避免 DNS 重绑定；</item>
/// <item>不自动跟随重定向，每一跳都重新检查（一个公网地址可以 302 到内网）；</item>
/// <item>系统配置了 HTTP 代理时（例如 Clash），向代理发 CONNECT 到核验过的 IP，代理只转发、不替我们解析域名，
///   否则内网地址可以借代理访问；</item>
/// <item>本机 DNS 是 Clash Fake-IP（全部解析到 198.18.0.0/15）时，改用公网 DNS 重新解析。</item>
/// </list>
/// 与 AIChat 的 http_fetch 使用同一套规则。
/// </summary>
internal static class PublicHttp
{
    private const int MaxRedirects = 5;

    public static HttpClient CreateClient(TimeSpan timeout) => new(CreateHandler()) { Timeout = timeout };

    /// <summary>GET 并手动跟随重定向，每一跳都先检查地址。地址不允许时抛出 <see cref="InvalidOperationException"/>。</summary>
    public static async Task<HttpResponseMessage> GetAsync(HttpClient client, string url, CancellationToken ct)
    {
        var uri = new Uri(url);
        for (var hop = 0; ; hop++)
        {
            ValidateUrl(uri);
            var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308) || response.Headers.Location is not { } location)
            {
                return response;
            }

            response.Dispose();
            if (hop >= MaxRedirects)
            {
                throw new HttpRequestException("Too many redirects.");
            }

            uri = location.IsAbsoluteUri ? location : new Uri(uri, location);
        }
    }

    public static void ValidateUrl(Uri url)
    {
        if (!url.IsAbsoluteUri || url.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(url.UserInfo))
        {
            throw new InvalidOperationException("Only public HTTP/HTTPS URLs without credentials are allowed.");
        }

        var host = url.DnsSafeHost.TrimEnd('.').Trim('[', ']').ToLowerInvariant();
        if (IPAddress.TryParse(host, out var address))
        {
            if (!IsPublicAddress(address))
            {
                throw new InvalidOperationException("Local, private and reserved addresses are blocked.");
            }
        }
        else if (!host.Contains('.') || host.EndsWith(".localhost") || host.EndsWith(".local") || host.EndsWith(".internal") ||
                 host is "metadata.google.internal" or "metadata.azure.internal")
        {
            throw new InvalidOperationException("Local and internal host names are blocked.");
        }
    }

    public static bool IsPublicAddress(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        var b = ip.GetAddressBytes();
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            // IANA 特殊用途地址段一律排除，包括云厂商元数据地址和链路本地地址。
            // https://www.iana.org/assignments/iana-ipv4-special-registry/
            return !(ip.Equals(IPAddress.Parse("168.63.129.16")) || b[0] is 0 or 10 or 127 || b[0] >= 224 ||
                     b[0] == 100 && b[1] is >= 64 and <= 127 || b[0] == 169 && b[1] == 254 ||
                     b[0] == 172 && b[1] is >= 16 and <= 31 ||
                     b[0] == 192 && (b[1] == 168 || b[1] == 0 && b[2] is 0 or 2 || b[1] == 88 && b[2] == 99) ||
                     b[0] == 198 && (b[1] is 18 or 19 || b[1] == 51 && b[2] == 100) ||
                     b[0] == 203 && b[1] == 0 && b[2] == 113);
        }

        if (ip.AddressFamily != AddressFamily.InterNetworkV6 || ip.ScopeId != 0)
        {
            return false;
        }

        // 只允许全球单播地址，排除特殊用途、隧道和文档地址段。
        // https://www.iana.org/assignments/iana-ipv6-special-registry/
        return (b[0] & 0xe0) == 0x20 &&
               !(b[0] == 0x20 && b[1] == 0x01 && (b[2] < 2 || b[2] == 0x0d && b[3] == 0xb8)) &&
               !(b[0] == 0x20 && b[1] == 0x02) &&
               !(b[0] == 0x3f && (b[1] == 0xfe || b[1] == 0xff));
    }

    internal static async Task<IPAddress[]> ResolvePublicAsync(string host, CancellationToken ct,
        Func<string, CancellationToken, Task<IPAddress[]>>? resolver = null,
        Func<string, CancellationToken, Task<IPAddress[]>>? publicResolver = null)
    {
        var addresses = await (resolver ?? Dns.GetHostAddressesAsync)(host.Trim('[', ']'), ct).ConfigureAwait(false);
        // 只识别域名全部解析到 198.18.0.0/15 的 Fake-IP 场景；绝不直接连接该地址。
        // 真正的内网解析、混合地址和用户输入的保留地址仍会被拒绝。
        if (!IPAddress.TryParse(host.Trim('[', ']'), out _) && addresses.Length > 0 && addresses.All(IsFakeIp))
        {
            addresses = await (publicResolver ?? PublicDnsResolver.ResolveAsync)(host, ct).ConfigureAwait(false);
        }

        if (addresses.Length == 0 || addresses.Any(ip => !IsPublicAddress(ip)))
        {
            throw new InvalidOperationException("The host resolves to a local, private or reserved address and is blocked.");
        }

        return addresses;
    }

    private static bool IsFakeIp(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        var bytes = ip.GetAddressBytes();
        // Clash/mihomo 开启 IPv6 时同时返回 2001:2::/48（RFC 5180 基准测试段，相当于 198.18.0.0/15 的 IPv6 版）。
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0 && bytes[3] == 0x02 && bytes[4] == 0 && bytes[5] == 0;
        }

        return ip.AddressFamily == AddressFamily.InterNetwork && bytes[0] == 198 && bytes[1] is 18 or 19;
    }

    /// <summary>
    /// 代理沿用系统设置（以前图片下载就是走系统代理的）：按请求地址取系统代理，是 http 代理时通过 CONNECT 隧道连接核验过的 IP；
    /// 代理不可用时退回直连。
    /// </summary>
    internal static SocketsHttpHandler CreateHandler(Func<Uri, Uri?>? proxyFor = null)
    {
        proxyFor ??= SystemProxyFor;
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            MaxResponseHeadersLength = 32,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            PooledConnectionLifetime = TimeSpan.FromMinutes(1),
            ConnectCallback = async (context, ct) =>
            {
                var addresses = await ResolvePublicAsync(context.DnsEndPoint.Host, ct).ConfigureAwait(false);
                var port = context.DnsEndPoint.Port;
                Exception? last = null;
                if (context.InitialRequestMessage.RequestUri is { } target && ParseProxy(proxyFor(target)) is { } tunnel)
                {
                    foreach (var ip in addresses.OrderBy(a => a.AddressFamily == AddressFamily.InterNetworkV6))
                    {
                        try
                        {
                            return await ConnectViaProxyAsync(tunnel, ip, port, ct).ConfigureAwait(false);
                        }
                        catch (Exception ex) when (!ct.IsCancellationRequested)
                        {
                            last = ex;
                        }
                    }

                    BotLog.Warning($"GithubView 经代理连接 {context.DnsEndPoint.Host} 失败，改为直连：{last?.Message}");
                }

                foreach (var ip in addresses)
                {
                    var socket = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                    try
                    {
                        await socket.ConnectAsync(new IPEndPoint(ip, port), ct).ConfigureAwait(false);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch (Exception ex) when (!ct.IsCancellationRequested)
                    {
                        socket.Dispose();
                        last = ex;
                    }
                    catch
                    {
                        socket.Dispose();
                        throw;
                    }
                }

                throw new HttpRequestException("Could not connect to the public HTTP target.", last);
            }
        };
    }

    private static Uri? SystemProxyFor(Uri target)
    {
        try
        {
            var proxy = HttpClient.DefaultProxy.GetProxy(target);
            return proxy is null || proxy == target ? null : proxy;
        }
        catch
        {
            return null;
        }
    }

    internal sealed record ProxyEndpoint(string Host, int Port, string? Authorization);

    internal static ProxyEndpoint? ParseProxy(Uri? proxy)
    {
        if (proxy is null || !proxy.IsAbsoluteUri || proxy.Scheme != "http")
        {
            return null;
        }

        string? auth = null;
        if (!string.IsNullOrEmpty(proxy.UserInfo))
        {
            auth = "Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Uri.UnescapeDataString(proxy.UserInfo)));
        }

        return new ProxyEndpoint(proxy.DnsSafeHost, proxy.Port, auth);
    }

    /// <summary>连到系统代理，CONNECT 到已核验的公网 IP。TLS 由 SocketsHttpHandler 在隧道上按原域名完成。</summary>
    internal static async Task<Stream> ConnectViaProxyAsync(ProxyEndpoint proxy, IPAddress target, int port, CancellationToken ct)
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(proxy.Host, proxy.Port, ct).ConfigureAwait(false);
            var stream = new NetworkStream(socket, ownsSocket: true);
            var authority = target.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{target}]:{port}" : $"{target}:{port}";
            var request = $"CONNECT {authority} HTTP/1.1\r\nHost: {authority}\r\n" +
                          (proxy.Authorization is null ? "" : $"Proxy-Authorization: {proxy.Authorization}\r\n") + "\r\n";
            await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(request), ct).ConfigureAwait(false);
            // 逐字节读到空行为止，避免把隧道里的后续数据读进缓冲区。
            var header = new List<byte>(256);
            var one = new byte[1];
            while (header.Count < 8192)
            {
                if (await stream.ReadAsync(one, ct).ConfigureAwait(false) == 0)
                {
                    throw new IOException("Proxy closed the connection.");
                }

                header.Add(one[0]);
                var n = header.Count;
                if (n >= 4 && header[n - 4] == '\r' && header[n - 3] == '\n' && header[n - 2] == '\r' && header[n - 1] == '\n')
                {
                    break;
                }
            }

            var statusLine = System.Text.Encoding.ASCII.GetString(header.ToArray()).Split("\r\n", 2)[0];
            var parts = statusLine.Split(' ', 3);
            if (parts.Length < 2 || !parts[0].StartsWith("HTTP/1.") || parts[1] != "200")
            {
                await stream.DisposeAsync().ConfigureAwait(false);
                throw new HttpRequestException($"Proxy CONNECT failed: {statusLine}");
            }

            return stream;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}

/// <summary>遇到本机 Fake-IP 时查询可信公网 DNS；DoH 连接固定公网地址，不依赖本机 DNS，也不关闭 TLS 验证。</summary>
internal static class PublicDnsResolver
{
    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            UseCookies = false,
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            MaxResponseHeadersLength = 16,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectCallback = async (context, ct) =>
            {
                if (context.DnsEndPoint.Host != "cloudflare-dns.com" || context.DnsEndPoint.Port != 443)
                {
                    throw new InvalidOperationException("Unexpected public DNS endpoint.");
                }

                Exception? last = null;
                foreach (var address in new[] { "1.1.1.1", "1.0.0.1" })
                {
                    var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                    try
                    {
                        await socket.ConnectAsync(new IPEndPoint(IPAddress.Parse(address), 443), ct).ConfigureAwait(false);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch (Exception ex) when (!ct.IsCancellationRequested)
                    {
                        socket.Dispose();
                        last = ex;
                    }
                    catch
                    {
                        socket.Dispose();
                        throw;
                    }
                }

                throw new HttpRequestException("Public DNS endpoint is unavailable.", last);
            }
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.Accept.ParseAdd("application/dns-json");
        return client;
    }

    public static async Task<IPAddress[]> ResolveAsync(string host, CancellationToken ct)
    {
        var answers = await Task.WhenAll(QueryAsync(host, 1, ct), QueryAsync(host, 28, ct)).ConfigureAwait(false);
        return answers.SelectMany(a => a).Distinct().ToArray();
    }

    private static async Task<IPAddress[]> QueryAsync(string host, int type, CancellationToken callerToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(callerToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        var ct = timeout.Token;
        var url = $"https://cloudflare-dns.com/dns-query?name={Uri.EscapeDataString(host)}&type={type}";
        using var response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > 32768)
        {
            throw new InvalidOperationException("DNS response exceeds size limit.");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var bytes = new byte[4096];
        int count;
        while ((count = await stream.ReadAsync(bytes, ct).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + count > 32768)
            {
                throw new InvalidOperationException("DNS response exceeds size limit.");
            }

            buffer.Write(bytes, 0, count);
        }

        using var doc = JsonDocument.Parse(buffer.ToArray());
        if (doc.RootElement.GetProperty("Status").GetInt32() != 0 ||
            doc.RootElement.TryGetProperty("TC", out var truncated) && truncated.GetBoolean())
        {
            throw new InvalidOperationException("Public DNS resolution failed.");
        }

        var ips = new List<IPAddress>();
        if (doc.RootElement.TryGetProperty("Answer", out var answers))
        {
            foreach (var answer in answers.EnumerateArray())
            {
                if (answer.GetProperty("type").GetInt32() == type &&
                    IPAddress.TryParse(answer.GetProperty("data").GetString(), out var ip))
                {
                    ips.Add(ip);
                }
            }
        }

        return ips.ToArray();
    }
}
