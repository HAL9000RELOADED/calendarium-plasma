using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Calendarium
{
    internal static class Program
    {
        public static Icon AppIcon;
        private static bool _fatalShown;

        [STAThread]
        private static void Main()
        {
            using (var mutex = new Mutex(true, @"Local\Calendarium-Widget", out bool first))
            {
                if (!first) return;   // already running: its tray icon is there

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += (s, e) => Log.Write("ui: " + e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("fatal: " + e.ExceptionObject);

                try { AppIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
                catch { AppIcon = SystemIcons.Application; }

                if (!File.Exists(Path.Combine(Paths.WebDir, "newtab.html")))
                {
                    MessageBox.Show("Cartella \"web\" mancante accanto a Calendarium.exe:\n" + Paths.WebDir,
                        "Calendarium", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                string runtime = null;
                try { runtime = CoreWebView2Environment.GetAvailableBrowserVersionString(); } catch { }
                if (string.IsNullOrEmpty(runtime))
                {
                    FatalWebView(null, true);
                    return;
                }
                Log.Write("start, WebView2 runtime " + runtime);
                Application.Run(new TrayContext());
            }
        }

        /// <summary>WebView2 unusable. Exits only if the widget itself failed (not the options window).</summary>
        public static void FatalWebView(Exception ex, bool exit)
        {
            if (ex != null) Log.Write("webview init: " + ex);
            if (_fatalShown) return;
            _fatalShown = exit;
            var r = MessageBox.Show(
                "Microsoft Edge WebView2 Runtime non disponibile" + (ex != null ? " (" + ex.Message + ")" : "") + ".\n\n" +
                "Di solito è già presente in Windows 10/11. Aprire la pagina di download?",
                "Calendarium", MessageBoxButtons.YesNo, MessageBoxIcon.Error);
            if (r == DialogResult.Yes) WebPage.OpenExternal("https://developer.microsoft.com/microsoft-edge/webview2/");
            if (exit) Application.Exit();
        }
    }

    /// <summary>Tray icon + the two windows; relays settings changes between them.</summary>
    internal sealed class TrayContext : ApplicationContext
    {
        private readonly WindowSettings _cfg = WindowSettings.Load();
        private WidgetForm _widget;
        private readonly System.Windows.Forms.Timer _watchdog = new System.Windows.Forms.Timer { Interval = 5000 };
        private bool _exiting;
        private DateTime _lastRebuild = DateTime.MinValue;

        // automatic location
        private readonly ToolStripMenuItem _autoLocItem;
        private readonly System.Windows.Forms.Timer _locTimer = new System.Windows.Forms.Timer { Interval = 3 * 3600 * 1000 };
        private readonly System.Windows.Forms.Timer _netDebounce = new System.Windows.Forms.Timer { Interval = 60 * 1000 };
        private readonly SynchronizationContext _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        private bool _locating, _locatedOnce;
        // "show-weather" as reported by the pages; off until they say otherwise.
        private volatile bool _weatherOn;
        private bool _redetect;   // weather switched on while a detection was running
        private readonly Dictionary<long, KeyValuePair<Location.Fix, bool>> _locPending = new Dictionary<long, KeyValuePair<Location.Fix, bool>>();
        private long _locSeq;
        private readonly NotifyIcon _tray;
        private OptionsForm _options;
        private readonly ToolStripMenuItem _lockItem, _autoHeightItem, _autostartItem, _opacityMenu, _desktopItem;

        public TrayContext()
        {
            WebPage.Message += OnPageMessage;
            WebPage.BrowserGone += () =>
            {
                // raised by every window of the dead browser: rebuild once
                if (DateTime.UtcNow - _lastRebuild < TimeSpan.FromSeconds(10)) return;
                // WebView2 runtime updated or killed: rebuild both windows.
                _options?.Close();
                RebuildWidget("browser process exited");
            };

            var menu = new ContextMenuStrip();
            menu.Items.Add("Impostazioni…", null, (s, e) => ShowOptions());
            _lockItem = new ToolStripMenuItem("Sposta / ridimensiona", null, (s, e) => ToggleLock());
            menu.Items.Add(_lockItem);
            _autoHeightItem = new ToolStripMenuItem("Altezza automatica", null, (s, e) =>
            {
                _widget.AutoHeight = !_widget.AutoHeight;
                SyncMenu();
            });
            menu.Items.Add(_autoHeightItem);
            _opacityMenu = new ToolStripMenuItem("Opacità finestra");
            foreach (var p in new[] { 100, 90, 80, 70, 60 })
            {
                var pct = p;
                _opacityMenu.DropDownItems.Add(new ToolStripMenuItem(pct + "%", null, (s, e) =>
                {
                    _widget.OpacityPercent = pct;
                    SyncMenu();
                }) { Tag = pct });
            }
            menu.Items.Add(_opacityMenu);
            _desktopItem = new ToolStripMenuItem("Aggancia al desktop (resta con Win+D)", null, (s, e) =>
            {
                _cfg.DesktopOwner = !_cfg.DesktopOwner;
                _cfg.Save();
                RebuildWidget("desktop owner " + _cfg.DesktopOwner);
                SyncMenu();
            });
            menu.Items.Add(_desktopItem);
            menu.Items.Add(new ToolStripSeparator());
            _autoLocItem = new ToolStripMenuItem("Posizione automatica", null, (s, e) =>
            {
                _cfg.AutoLocation = !_cfg.AutoLocation;
                _cfg.Save();
                if (_cfg.AutoLocation) DetectLocation(false);
                SyncMenu();
            });
            menu.Items.Add(_autoLocItem);
            menu.Items.Add("Rileva posizione ora", null, (s, e) => DetectLocation(true));
            menu.Items.Add(new ToolStripSeparator());
            _autostartItem = new ToolStripMenuItem("Avvia con Windows", null, (s, e) =>
            {
                try { Autostart.Enabled = !Autostart.Enabled; }
                catch (Exception ex) { MessageBox.Show(ex.Message, "Calendarium"); }
                SyncMenu();
            });
            menu.Items.Add(_autostartItem);
            menu.Items.Add("Ricarica", null, (s, e) => _widget.View.CoreWebView2?.Reload());
            menu.Items.Add("Apri cartella log", null, (s, e) =>
            {
                Directory.CreateDirectory(Paths.DataDir);
                System.Diagnostics.Process.Start("explorer.exe", "\"" + Paths.DataDir + "\"");
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Esci", null, (s, e) => ExitThread());
            menu.Opening += (s, e) => SyncMenu();

            _tray = new NotifyIcon
            {
                Icon = Program.AppIcon,
                Text = "Calendarium",
                ContextMenuStrip = menu,
                Visible = true,
            };
            _tray.DoubleClick += (s, e) => ShowOptions();

            CreateWidget();
            SyncMenu();

            // Explorer restarts destroy the desktop window and with it the
            // widget it owns; at logon (autostart) the desktop may not exist
            // yet. Check every few seconds and rebuild when needed.
            _watchdog.Tick += (s, e) => CheckWidget();
            _watchdog.Start();

            // Re-check the location now and then, and after a network change
            // (laptop moved to another network); 60 s debounce.
            _locTimer.Tick += (s, e) => DetectLocation(false);
            _locTimer.Start();
            _netDebounce.Tick += (s, e) => { _netDebounce.Stop(); DetectLocation(false); };
            System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        }

        private void OnNetworkChanged(object sender, EventArgs e)
        {
            _ui.Post(_ => { if (!_exiting) { _netDebounce.Stop(); _netDebounce.Start(); } }, null);
        }

        /// <summary>Find the location and hand it to the widget page (which knows the user's settings).</summary>
        private async void DetectLocation(bool force)
        {
            if (_exiting || _locating || (!force && !_cfg.AutoLocation)) return;
            _locating = true;
            try
            {
                var fix = await Task.Run(() => Location.DetectAsync(() => _weatherOn));
                if (_exiting) return;
                if (fix == null)
                {
                    if (force) Balloon("Posizione non rilevata",
                        _weatherOn
                            ? "Né la posizione di Windows né quella da IP sono disponibili. Dettagli nel log."
                            : "La posizione di Windows non è disponibile. Quella da IP si usa solo con il meteo attivo.",
                        ToolTipIcon.Warning);
                    return;
                }
                long id = ++_locSeq;
                _locPending[id] = new KeyValuePair<Location.Fix, bool>(fix, force);
                object expect = double.IsNaN(_cfg.LastLat) ? null
                    : new Dictionary<string, object> { ["lat"] = _cfg.LastLat, ["lon"] = _cfg.LastLon };
                WebPage.Post(_widget.View, new Dictionary<string, object>
                {
                    ["type"] = "setLocation", ["id"] = id, ["lat"] = fix.Lat, ["lon"] = fix.Lon,
                    ["label"] = fix.Label, ["expect"] = expect, ["force"] = force,
                });
            }
            catch (Exception ex) { Log.Write("location: " + ex.Message); }
            finally
            {
                _locating = false;
                if (_redetect)
                {
                    _redetect = false;
                    if (_weatherOn) _ui.Post(_ => DetectLocation(false), null);
                }
            }
        }

        private void OnLocationResult(Dictionary<string, object> m)
        {
            long id = m.TryGetValue("id", out var i) ? Convert.ToInt64(i) : 0;
            if (!_locPending.TryGetValue(id, out var p)) return;
            _locPending.Remove(id);
            var fix = p.Key; bool force = p.Value;
            bool applied = m.TryGetValue("applied", out var a) && a is bool b && b;
            string reason = m.TryGetValue("reason", out var r) ? r as string ?? "" : "";

            if (applied)
            {
                bool changed = double.IsNaN(_cfg.LastLat) || Math.Abs(_cfg.LastLat - fix.Lat) > 0.005 || Math.Abs(_cfg.LastLon - fix.Lon) > 0.005;
                _cfg.LastLat = fix.Lat; _cfg.LastLon = fix.Lon;
                _cfg.Save();
                if (force || changed)
                    Balloon("Posizione: " + fix.Label,
                        fix.Source == "Windows"
                            ? "Rilevata dal servizio di localizzazione di Windows."
                            : "Stimata dall'IP pubblico (" + fix.Source + "): con rete aziendale o VPN può essere la sede del provider. "
                              + "Per una posizione precisa attiva Impostazioni Windows › Privacy › Posizione, oppure scegli la città in Impostazioni.",
                        ToolTipIcon.Info);
            }
            else if (reason == "manual")
            {
                // The user picked a location in the settings: keep it.
                _cfg.AutoLocation = false;
                _cfg.Save();
                Log.Write("location: manual location set by the user, auto-location turned off");
                SyncMenu();
            }
            else Log.Write("location: not applied: " + reason);
        }

        private void Balloon(string title, string text, ToolTipIcon icon)
        {
            try { _tray.ShowBalloonTip(8000, title, text, icon); } catch { }
        }

        private void CreateWidget()
        {
            _widget = new WidgetForm(_cfg);
            _widget.PageReady += w =>
            {
                if (_locatedOnce || w != _widget) return;
                _locatedOnce = true;
                DetectLocation(false);
            };
            _widget.Show();
            _widget.Start();
        }

        private void RebuildWidget(string why)
        {
            if (_exiting) return;
            Log.Write("widget rebuilt: " + why);
            _lastRebuild = DateTime.UtcNow;
            var old = _widget;
            CreateWidget();
            if (old != null && !old.IsDisposed)
            {
                old.Exiting = true;
                try { old.Close(); old.Dispose(); } catch (Exception ex) { Log.Write("old widget: " + ex.Message); }
            }
        }

        private void CheckWidget()
        {
            if (_exiting) return;
            if (_widget == null || _widget.IsDisposed || !_widget.IsHandleCreated || !Native.IsWindow(_widget.Handle))
            {
                RebuildWidget("window gone");
                return;
            }
            if (!_cfg.DesktopOwner) return;
            // Rebuild only when the desktop window itself is new (not when the
            // owner simply could not be set: that would rebuild every 5 s).
            var desktop = Native.Desktop();
            if (desktop != IntPtr.Zero && desktop != _widget.OwnerAtCreation)
                RebuildWidget(_widget.OwnerAtCreation == IntPtr.Zero ? "desktop ready" : "desktop changed");
        }

        private void SyncMenu()
        {
            _lockItem.Text = _widget.Locked ? "Sposta / ridimensiona" : "Blocca posizione";
            _autoHeightItem.Checked = _widget.AutoHeight;
            _desktopItem.Checked = _cfg.DesktopOwner;
            _autoLocItem.Checked = _cfg.AutoLocation;
            foreach (ToolStripMenuItem it in _opacityMenu.DropDownItems)
                it.Checked = (int)it.Tag == _widget.OpacityPercent;
            try { _autostartItem.Checked = Autostart.Enabled; } catch { _autostartItem.Enabled = false; }
        }

        private void ToggleLock()
        {
            _widget.Locked = !_widget.Locked;
            SyncMenu();
        }

        private void ShowOptions()
        {
            if (_options == null || _options.IsDisposed)
            {
                _options = new OptionsForm();
                _options.FormClosed += (s, e) => _options = null;
                _options.Show();
            }
            else
            {
                if (_options.WindowState == FormWindowState.Minimized) _options.WindowState = FormWindowState.Normal;
                _options.Activate();
            }
        }

        private void OnPageMessage(WebView2 from, string type, Dictionary<string, object> m)
        {
            switch (type)
            {
                case "storageChanged":
                    // browser.storage.onChanged must reach the other window too
                    // (options page saves -> widget reloads its settings).
                    var relay = new Dictionary<string, object> { ["type"] = "storageChanged", ["changes"] = m.TryGetValue("changes", out var c) ? c : null };
                    if (from != _widget.View) WebPage.Post(_widget.View, relay);
                    if (_options != null && from != _options.View) WebPage.Post(_options.View, relay);
                    break;
                case "contentHeight":
                    if (from == _widget.View && m.TryGetValue("px", out var px))
                        _widget.OnContentHeight(Convert.ToInt32(px));
                    break;
                case "weather":
                    bool on = m.TryGetValue("enabled", out var en) && en is bool enb && enb;
                    bool turnedOn = on && !_weatherOn;
                    if (on != _weatherOn) Log.Write("weather: " + (on ? "on" : "off"));
                    _weatherOn = on;
                    // Before the page is ready, PageReady does the detection.
                    if (turnedOn && _locatedOnce)
                    {
                        if (_locating) _redetect = true;
                        else DetectLocation(false);
                    }
                    break;
                case "locationResult":
                    if (from == _widget.View) OnLocationResult(m);
                    break;
                case "reloadWidget":
                    _widget.View.CoreWebView2?.Reload();
                    break;
                case "openOptions":
                    ShowOptions();
                    break;
            }
        }

        protected override void ExitThreadCore()
        {
            _exiting = true;
            _watchdog.Stop();
            _locTimer.Stop();
            _netDebounce.Stop();
            System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
            _tray.Visible = false;
            _tray.Dispose();
            _options?.Close();
            _widget.Exiting = true;
            _widget.Close();
            base.ExitThreadCore();
        }
    }
}
