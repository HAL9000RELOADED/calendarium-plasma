using System;
using System.Collections.Generic;
using System.Device.Location;
using System.Globalization;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Calendarium
{
    /// <summary>
    /// Automatic location for sun/moon times and weather, like a map app:
    /// 1. Windows location service (Wi-Fi/GPS; needs Settings > Privacy >
    ///    Location on, including "let desktop apps access your location"),
    /// 2. otherwise, only while the weather is switched on, the public IP (only
    ///    city-level, and behind a corporate network/VPN it is where the
    ///    company's Internet exit is).
    /// Coordinates are rounded to 2 decimals (~1 km).
    /// </summary>
    internal static class Location
    {
        internal sealed class Fix
        {
            public double Lat, Lon;
            public string Label;    // shown in the settings page ("location-search")
            public string Source;   // "Windows" or the IP service host
        }

        private static readonly TimeSpan WindowsTimeout = TimeSpan.FromSeconds(15);

        // Tried in order; all HTTPS, no API key.
        private static readonly string[] IpServices =
        {
            "https://ipinfo.io/json",
            "https://ipwho.is/",
            "https://get.geojs.io/v1/ip/geo.json",
        };

        /// <summary>Call from a worker thread. Null if nothing worked.
        /// <paramref name="allowIp"/> is asked before every IP service.</summary>
        public static async Task<Fix> DetectAsync(Func<bool> allowIp)
        {
            var fix = FromWindows();
            if (fix != null) return fix;
            foreach (var url in IpServices)
            {
                if (!allowIp())
                {
                    Log.Write("location: weather off, public IP not sent");
                    return null;
                }
                fix = await FromIpAsync(url).ConfigureAwait(false);
                if (fix != null) return fix;
            }
            Log.Write("location: no source available");
            return null;
        }

        private static Fix FromWindows()
        {
            try
            {
                using (var w = new GeoCoordinateWatcher(GeoPositionAccuracy.Default))
                {
                    // Synchronous wait (worker thread): returns false if the
                    // service is off, denied to desktop apps, or no fix in time.
                    bool started = w.TryStart(true, WindowsTimeout);
                    var loc = w.Position.Location;
                    if (!started || w.Permission == GeoPositionPermission.Denied || loc == null || loc.IsUnknown)
                    {
                        Log.Write("location: Windows location unavailable (status " + w.Status + ", permission " + w.Permission + ")");
                        return null;
                    }
                    var f = Make(loc.Latitude, loc.Longitude, null, "Windows");
                    Log.Write("location: Windows " + f.Lat.ToString(CultureInfo.InvariantCulture) + ","
                              + f.Lon.ToString(CultureInfo.InvariantCulture) + " (±" + Math.Round(loc.HorizontalAccuracy) + " m)");
                    return f;
                }
            }
            catch (Exception ex)
            {
                Log.Write("location: Windows location error: " + ex.Message);
                return null;
            }
        }

        private static async Task<Fix> FromIpAsync(string url)
        {
            var r = await NetBridge.GetLocationAsync(url).ConfigureAwait(false);
            if (r.Status != 200) return null;
            try
            {
                var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(r.Body);
                double lat, lon;
                if (d.TryGetValue("loc", out var loc) && loc is string s && s.Contains(","))
                {   // ipinfo.io: "lat,lon"
                    var parts = s.Split(',');
                    lat = Num(parts[0]); lon = Num(parts[1]);
                }
                else
                {   // ipwho.is / geojs: latitude, longitude (number or string)
                    if (d.TryGetValue("success", out var ok) && ok is bool b && !b) return null;
                    lat = Num(d.TryGetValue("latitude", out var a) ? a : null);
                    lon = Num(d.TryGetValue("longitude", out var o) ? o : null);
                }
                if (double.IsNaN(lat) || double.IsNaN(lon) || Math.Abs(lat) > 90 || Math.Abs(lon) > 180
                    || (lat == 0 && lon == 0)) return null;

                string city = Str(d, "city"), country = Str(d, "country");
                var label = city.Length > 0 ? city + (country.Length > 0 ? ", " + country : "") : null;
                var f = Make(lat, lon, label, new Uri(url).Host);
                Log.Write("location: IP via " + f.Source + " -> " + f.Label);
                return f;
            }
            catch (Exception ex)
            {
                Log.Write("location: bad answer from " + url + ": " + ex.Message);
                return null;
            }
        }

        private static Fix Make(double lat, double lon, string place, string source)
        {
            lat = Math.Round(lat, 2); lon = Math.Round(lon, 2);
            var coords = lat.ToString("0.00", CultureInfo.InvariantCulture) + ", " + lon.ToString("0.00", CultureInfo.InvariantCulture);
            var label = source == "Windows"
                ? "Posizione di Windows (" + coords + ")"
                : (place ?? coords) + " (da IP)";
            return new Fix { Lat = lat, Lon = lon, Label = label, Source = source };
        }

        private static double Num(object v)
        {
            if (v == null) return double.NaN;
            if (v is decimal m) return (double)m;
            if (v is int i) return i;
            if (v is double d) return d;
            return double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture).Trim(), NumberStyles.Float,
                                   CultureInfo.InvariantCulture, out var r) ? r : double.NaN;
        }

        private static string Str(Dictionary<string, object> d, string k)
            => d.TryGetValue(k, out var v) && v is string s ? s.Trim() : "";
    }
}
