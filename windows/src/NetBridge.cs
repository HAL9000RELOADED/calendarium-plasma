using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Calendarium
{
    /// <summary>
    /// Internet access for the widget: the page's fetch() calls to the
    /// Wikipedia and Open-Meteo APIs are relayed here (see host-shim.js).
    /// Going through HttpClient instead of the page itself means: system
    /// proxy settings (including PAC and authenticating corporate proxies
    /// with the Windows login), no CORS, and a strict host allowlist.
    /// </summary>
    internal static class NetBridge
    {
        // Only these hosts, only https, only GET.
        private static readonly HashSet<string> AllowedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "api.wikimedia.org",
            "api.open-meteo.com",
        };

        // Request headers the page may set; everything else is dropped.
        private static readonly HashSet<string> ForwardedHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Api-User-Agent", "Accept", "Accept-Language",
        };

        private const int MaxBodyBytes = 8 * 1024 * 1024;
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);
        private const int MaxParallel = 4;
        private const int MaxRedirects = 3;

        private static readonly SemaphoreSlim Gate = new SemaphoreSlim(MaxParallel);

        // Short memory cache of successful answers. The extension caches
        // only "useful" responses itself; e.g. it.wikipedia's featured feed
        // has no article of the day, so the page would download it again
        // (~130 KB) on every 60 s refresh, all day long.
        private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(30);
        private const long CacheMaxChars = 16 * 1024 * 1024;
        private static readonly Dictionary<string, KeyValuePair<DateTime, Result>> Cache =
            new Dictionary<string, KeyValuePair<DateTime, Result>>(StringComparer.Ordinal);
        private static readonly HttpClient Client = CreateClient();

        internal sealed class Result
        {
            public int Status;          // 0 = network error / refused
            public string StatusText = "";
            public string Body = "";
            public string ContentType = "";
            public string Error = "";
        }

        private static HttpClient CreateClient()
        {
            // TLS 1.2 (+1.3 where the OS has it) even if the machine's
            // .NET defaults are old-fashioned.
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12 | (SecurityProtocolType)12288; }
            catch (NotSupportedException) { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }

            var proxy = WebRequest.GetSystemWebProxy();          // Internet Options: manual, PAC, WPAD
            proxy.Credentials = CredentialCache.DefaultCredentials; // NTLM/Kerberos proxy auth with the Windows login
            var handler = new HttpClientHandler
            {
                Proxy = proxy,
                UseProxy = true,
                // gzip only: Open-Meteo answers "deflate" with a zlib header, which
                // .NET Framework's DeflateStream cannot read (InvalidDataException).
                AutomaticDecompression = DecompressionMethods.GZip,
                AllowAutoRedirect = false,   // followed by hand, see GetAsync
                UseCookies = false,
            };
            var client = new HttpClient(handler) { Timeout = System.Threading.Timeout.InfiniteTimeSpan }; // deadline per request in GetAsync
            var ver = typeof(NetBridge).Assembly.GetName().Version;
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Calendarium-Windows/" + ver.Major + "." + ver.Minor + "." + ver.Build + " (desktop widget; WebView2)");
            return client;
        }

        // IP geolocation (Location.cs): used by the host only, never reachable from the page.
        private static readonly HashSet<string> LocationHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ipinfo.io", "ipwho.is", "get.geojs.io",
        };

        /// <summary>Page fetch() relay. Call from a worker thread (Task.Run): proxy discovery can block.</summary>
        public static Task<Result> GetAsync(string url, IDictionary<string, object> headers)
            => FetchAsync(url, headers, AllowedHosts);

        /// <summary>Host-side IP geolocation lookup. Worker thread.</summary>
        public static Task<Result> GetLocationAsync(string url)
            => FetchAsync(url, null, LocationHosts);

        private static async Task<Result> FetchAsync(string url, IDictionary<string, object> headers, HashSet<string> allow)
        {
            if (!Allowed(url, allow, out var uri))
            {
                Log.Write("net: refused " + url);
                return new Result { Error = "host not allowed" };
            }

            lock (Cache)
            {
                if (Cache.TryGetValue(uri.AbsoluteUri, out var hit) && DateTime.UtcNow - hit.Key < CacheTtl)
                    return hit.Value;
            }

            await Gate.WaitAsync().ConfigureAwait(false);
            // One deadline for everything: headers, redirects and body.
            using (var cts = new CancellationTokenSource(Timeout))
            {
                try
                {
                    var target = uri;
                    for (int hop = 0; ; hop++)
                    {
                        using (var req = new HttpRequestMessage(HttpMethod.Get, target))
                        {
                            if (headers != null)
                                foreach (var kv in headers)
                                    if (ForwardedHeaders.Contains(kv.Key) && kv.Value != null)
                                        req.Headers.TryAddWithoutValidation(kv.Key, kv.Value.ToString());

                            using (var resp = await Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false))
                            {
                                int code = (int)resp.StatusCode;
                                if (code >= 300 && code < 400 && resp.Headers.Location != null)
                                {
                                    // Redirects are followed by hand so every hop is checked
                                    // against the allowlist before it is requested.
                                    var next = resp.Headers.Location.IsAbsoluteUri
                                        ? resp.Headers.Location : new Uri(target, resp.Headers.Location);
                                    if (hop >= MaxRedirects || !Allowed(next.AbsoluteUri, allow, out next))
                                    {
                                        Log.Write("net: redirect refused " + url + " -> " + resp.Headers.Location);
                                        return new Result { Error = "redirect not allowed" };
                                    }
                                    target = next;
                                    continue;
                                }

                                var result = new Result
                                {
                                    Status = code,
                                    StatusText = resp.ReasonPhrase ?? "",
                                    ContentType = resp.Content.Headers.ContentType?.ToString() ?? "application/json",
                                };
                                result.Body = await ReadLimitedAsync(resp.Content, cts.Token).ConfigureAwait(false);
                                if (code != 200) Log.Write("net: HTTP " + code + " " + url);
                                else Remember(uri.AbsoluteUri, result);
                                return result;
                            }
                        }
                    }
                }
                catch (Exception ex) when (cts.IsCancellationRequested)
                {
                    Log.Write("net: timeout " + url + " (" + ex.GetType().Name + ")");
                    return new Result { Error = "timeout" };
                }
                catch (Exception ex)
                {
                    // Offline, DNS, proxy refused, TLS... the extension's
                    // modules treat this like a failed fetch and keep their cache.
                    Log.Write("net: " + url + " -> " + Flatten(ex));
                    return new Result { Error = ex.GetBaseException().Message };
                }
                finally
                {
                    Gate.Release();
                }
            }
        }

        private static bool Allowed(string url, HashSet<string> allow, out Uri uri)
        {
            return Uri.TryCreate(url, UriKind.Absolute, out uri)
                && uri.Scheme == Uri.UriSchemeHttps
                && uri.IsDefaultPort
                && string.IsNullOrEmpty(uri.UserInfo)
                && allow.Contains(uri.Host);
        }

        private static void Remember(string url, Result r)
        {
            lock (Cache)
            {
                var now = DateTime.UtcNow;
                long size = 0;
                foreach (var key in new List<string>(Cache.Keys))
                {
                    if (now - Cache[key].Key >= CacheTtl) Cache.Remove(key);
                    else size += Cache[key].Value.Body.Length;
                }
                if (size + r.Body.Length > CacheMaxChars) Cache.Clear();
                Cache[url] = new KeyValuePair<DateTime, Result>(now, r);
            }
        }

        private static async Task<string> ReadLimitedAsync(HttpContent content, CancellationToken ct)
        {
            using (var stream = await content.ReadAsStreamAsync().ConfigureAwait(false))
            using (ct.Register(() => stream.Dispose()))   // net48 streams don't always honour the token
            using (var ms = new MemoryStream())
            {
                var buf = new byte[81920];
                int n;
                while ((n = await stream.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false)) > 0)
                {
                    if (ms.Length + n > MaxBodyBytes)
                        throw new InvalidDataException("response larger than " + MaxBodyBytes + " bytes");
                    ms.Write(buf, 0, n);
                }
                ct.ThrowIfCancellationRequested();
                // The two APIs answer JSON in UTF-8.
                return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
            }
        }

        private static string Flatten(Exception ex)
        {
            var sb = new StringBuilder();
            for (var e = ex; e != null; e = e.InnerException)
            {
                if (sb.Length > 0) sb.Append(" <- ");
                sb.Append(e.GetType().Name).Append(": ").Append(e.Message);
            }
            return sb.ToString();
        }
    }
}
