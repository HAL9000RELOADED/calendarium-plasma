using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Calendarium
{
    internal static class Paths
    {
        public static readonly string AppDir = AppDomain.CurrentDomain.BaseDirectory;
        public static readonly string WebDir = Path.Combine(AppDir, "web");
        public static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Calendarium");
        public static readonly string WebViewData = Path.Combine(DataDir, "WebView2");
        public static readonly string SettingsFile = Path.Combine(DataDir, "window.ini");
        public static readonly string LogFile = Path.Combine(DataDir, "calendarium.log");
    }

    /// <summary>Small diagnostic log (network errors mostly), capped at ~1 MB.</summary>
    internal static class Log
    {
        private static readonly object Sync = new object();

        public static void Write(string line)
        {
            // One line per entry: no control characters, bounded length
            // (lines can contain URLs supplied by the page).
            var sb = new StringBuilder(Math.Min(line?.Length ?? 0, 2000));
            foreach (var ch in line ?? "")
            {
                if (sb.Length >= 2000) { sb.Append('…'); break; }
                sb.Append(char.IsControl(ch) ? ' ' : ch);
            }
            line = sb.ToString();
            try
            {
                lock (Sync)
                {
                    Directory.CreateDirectory(Paths.DataDir);
                    var fi = new FileInfo(Paths.LogFile);
                    if (fi.Exists && fi.Length > 1024 * 1024)
                    {
                        var old = Paths.LogFile + ".1";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(Paths.LogFile, old);
                    }
                    File.AppendAllText(Paths.LogFile,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + line + Environment.NewLine,
                        Encoding.UTF8);
                }
            }
            catch { /* logging must never break the widget */ }
        }
    }

    /// <summary>Window placement and widget options, kept in %LOCALAPPDATA%\Calendarium\window.ini.</summary>
    internal sealed class WindowSettings
    {
        public int X = int.MinValue, Y = int.MinValue, Width = 420, Height = 700;
        public bool AutoHeight = true;
        public bool Locked = true;
        public int OpacityPercent = 100;
        public bool DesktopOwner = true;   // owned by Progman: survives Win+D
        public bool AutoLocation = true;   // Windows location / public IP, see Location.cs
        public double LastLat = double.NaN, LastLon = double.NaN;   // what auto-location last wrote

        public static WindowSettings Load()
        {
            var s = new WindowSettings();
            try
            {
                if (!File.Exists(Paths.SettingsFile)) return s;
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var raw in File.ReadAllLines(Paths.SettingsFile))
                {
                    int eq = raw.IndexOf('=');
                    if (eq > 0) map[raw.Substring(0, eq).Trim()] = raw.Substring(eq + 1).Trim();
                }
                int I(string k, int d) => map.TryGetValue(k, out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var r) ? r : d;
                bool B(string k, bool d) => map.TryGetValue(k, out var v) ? v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase) : d;
                s.X = I("X", s.X); s.Y = I("Y", s.Y);
                s.Width = Math.Max(200, I("Width", s.Width));
                s.Height = Math.Max(150, I("Height", s.Height));
                s.AutoHeight = B("AutoHeight", s.AutoHeight);
                s.Locked = B("Locked", s.Locked);
                s.OpacityPercent = Math.Max(30, Math.Min(100, I("Opacity", s.OpacityPercent)));
                s.DesktopOwner = B("DesktopOwner", s.DesktopOwner);
                s.AutoLocation = B("AutoLocation", s.AutoLocation);
                double D(string k) => map.TryGetValue(k, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) ? r : double.NaN;
                s.LastLat = D("LastLat"); s.LastLon = D("LastLon");
            }
            catch (Exception ex) { Log.Write("settings: " + ex.Message); }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Paths.DataDir);
                File.WriteAllText(Paths.SettingsFile, string.Format(CultureInfo.InvariantCulture,
                    "X={0}\r\nY={1}\r\nWidth={2}\r\nHeight={3}\r\nAutoHeight={4}\r\nLocked={5}\r\nOpacity={6}\r\nDesktopOwner={7}\r\n"
                    + "AutoLocation={8}\r\nLastLat={9}\r\nLastLon={10}\r\n",
                    X, Y, Width, Height, AutoHeight ? 1 : 0, Locked ? 1 : 0, OpacityPercent, DesktopOwner ? 1 : 0,
                    AutoLocation ? 1 : 0, double.IsNaN(LastLat) ? "" : LastLat.ToString("R", CultureInfo.InvariantCulture),
                    double.IsNaN(LastLon) ? "" : LastLon.ToString("R", CultureInfo.InvariantCulture)));
            }
            catch (Exception ex) { Log.Write("settings: " + ex.Message); }
        }
    }

    /// <summary>"Start with Windows" = HKCU Run key (no admin rights needed).</summary>
    internal static class Autostart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Name = "Calendarium";
        private static string Command => "\"" + System.Windows.Forms.Application.ExecutablePath + "\"";

        public static bool Enabled
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return string.Equals(k?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase);
            }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue(Name, Command);
                    else k.DeleteValue(Name, false);
                }
            }
        }
    }

    internal static class Native
    {
        public const int WM_WINDOWPOSCHANGING = 0x0046;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_CAPTION = 0x00C00000;
        public const int WS_THICKFRAME = 0x00040000;
        public const uint GW_OWNER = 4;
        public const uint SWP_NOZORDER = 0x0004;
        public static readonly IntPtr HWND_BOTTOM = new IntPtr(1);

        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPOS
        {
            public IntPtr hwnd, hwndInsertAfter;
            public int x, y, cx, cy;
            public uint flags;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindow(IntPtr hWnd);

        public static IntPtr Desktop() => FindWindow("Progman", null);
    }
}
