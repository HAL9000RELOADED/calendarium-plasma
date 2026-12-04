using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Calendarium
{
    /// <summary>
    /// Wires one WebView2 control to the extension files: virtual host for
    /// web\, the browser.* shim, the network bridge and external links.
    /// </summary>
    internal static class WebPage
    {
        public const string Host = "calendarium.example";   // reserved TLD, never resolves on the network
        public static readonly string Origin = "https://" + Host + "/";

        private static Task<CoreWebView2Environment> _env;
        private static string _shimPrefix, _shimMessages;
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };

        /// <summary>Raised for messages the page sends that concern the app (not fetch).</summary>
        public static event Action<WebView2, string, Dictionary<string, object>> Message;

        /// <summary>The WebView2 browser process is gone (runtime update, killed): windows must be rebuilt.</summary>
        public static event Action BrowserGone;

        public static async Task<CoreWebView2Environment> Environment()
        {
            // One environment = one browser process and one profile: both
            // windows share localStorage, i.e. the extension's settings.
            var t = _env ?? (_env = CoreWebView2Environment.CreateAsync(null, Paths.WebViewData));
            try { return await t; }
            catch { if (_env == t) _env = null; throw; }   // let the next window retry
        }

        public static async Task InitAsync(WebView2 view, string page, string file)
        {
            await view.EnsureCoreWebView2Async(await Environment());
            var core = view.CoreWebView2;
            var st = core.Settings;
            st.AreDevToolsEnabled = Debugger.IsAttached || System.Environment.GetEnvironmentVariable("CALENDARIUM_DEVTOOLS") == "1";
            st.AreDefaultContextMenusEnabled = st.AreDevToolsEnabled;
            st.IsStatusBarEnabled = false;
            st.IsZoomControlEnabled = false;
            st.AreBrowserAcceleratorKeysEnabled = page != "widget";
            st.IsGeneralAutofillEnabled = false;
            st.IsPasswordAutosaveEnabled = false;

            core.SetVirtualHostNameToFolderMapping(Host, Paths.WebDir, CoreWebView2HostResourceAccessKind.DenyCors);
            await core.AddScriptToExecuteOnDocumentCreatedAsync(ShimFor(page));

            core.WebMessageReceived += (s, e) => OnMessage(view, e);
            core.NewWindowRequested += (s, e) => { e.Handled = true; OpenExternal(e.Uri); };
            core.NavigationStarting += (s, e) =>
            {
                if (!e.Uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase))
                {
                    e.Cancel = true;
                    OpenExternal(e.Uri);
                }
            };
            core.ProcessFailed += (s, e) =>
            {
                Log.Write("webview: process failed (" + e.ProcessFailedKind + ") on " + page);
                switch (e.ProcessFailedKind)
                {
                    case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                        _env = null;
                        view.BeginInvoke(new Action(() => BrowserGone?.Invoke()));
                        break;
                    case CoreWebView2ProcessFailedKind.RenderProcessExited:
                    case CoreWebView2ProcessFailedKind.RenderProcessUnresponsive:
                    case CoreWebView2ProcessFailedKind.FrameRenderProcessExited:
                        try { core.Reload(); } catch { }
                        break;
                }
            };
            core.Navigate(Origin + file);
        }

        /// <summary>Send a message object to a page (as a JSON string, see host-shim.js).</summary>
        public static void Post(WebView2 view, object msg)
        {
            try { if (view != null && !view.IsDisposed) view.CoreWebView2?.PostWebMessageAsString(Json.Serialize(msg)); }
            catch (Exception ex) { Log.Write("webview: post failed: " + ex.Message); }
        }

        private static async void OnMessage(WebView2 view, CoreWebView2WebMessageReceivedEventArgs e)
        {
            // Only our own pages may talk to the host.
            if (!e.Source.StartsWith(Origin, StringComparison.OrdinalIgnoreCase)) return;
            Dictionary<string, object> m;
            try { m = Json.Deserialize<Dictionary<string, object>>(e.TryGetWebMessageAsString()); }
            catch { return; }
            if (m == null || !(m.TryGetValue("type", out var t) && t is string type)) return;

            if (type == "fetch")
            {
                var id = m.TryGetValue("id", out var i) ? i : null;
                var url = m.TryGetValue("url", out var u) ? u as string : null;
                var headers = m.TryGetValue("headers", out var h) ? h as Dictionary<string, object> : null;
                // Off the UI thread: proxy discovery (WPAD/PAC) can block.
                var r = await Task.Run(() => NetBridge.GetAsync(url, headers));
                if (view.IsDisposed) return;
                Post(view, new Dictionary<string, object>
                {
                    ["type"] = "fetchResult", ["id"] = id, ["url"] = url, ["status"] = r.Status,
                    ["statusText"] = r.StatusText, ["body"] = r.Body,
                    ["contentType"] = r.ContentType, ["error"] = r.Error,
                });
                return;
            }
            Message?.Invoke(view, type, m);
        }

        public static void OpenExternal(string uri)
        {
            if (Uri.TryCreate(uri, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp))
            {
                try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); }
                catch (Exception ex) { Log.Write("open " + uri + ": " + ex.Message); }
            }
        }

        private static string ShimFor(string page)
        {
            if (_shimPrefix == null)
            {
                // i18n: Windows UI language if the extension has it, English
                // underneath for missing keys (Firefox's default_locale rule).
                var lang = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
                if (!File.Exists(Path.Combine(Paths.WebDir, "_locales", lang, "messages.json"))) lang = "en";
                string Read(string l)
                {
                    var p = Path.Combine(Paths.WebDir, "_locales", l, "messages.json");
                    return File.Exists(p) ? File.ReadAllText(p) : "{}";
                }
                var shim = File.ReadAllText(Path.Combine(Paths.AppDir, "host-shim.js"));
                _shimMessages = "lang: " + Json.Serialize(lang)
                    + ", messages: Object.assign(" + Read("en") + ", " + (lang == "en" ? "{}" : Read(lang)) + ")";
                _shimPrefix = shim;
            }
            return "window.__CAL_HOST = { page: " + Json.Serialize(page) + ", " + _shimMessages + " };\n" + _shimPrefix;
        }
    }
}
