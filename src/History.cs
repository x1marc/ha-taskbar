using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace HaTaskbar
{
    using Dict = Dictionary<string, object>;

    // Verlaufskurven. Bevorzugt die fertigen Statistiken von HA (5-Minuten-Mittel), weil z. B. Strommesser
    // pro Tag zehntausende Einzelwerte speichern. Nur Sensoren ohne Statistik kommen aus der Historie.
    public static class History
    {
        public class Curve
        {
            public List<Point> Points;  // beide Achsen 0..1
            public double Min, Max;
            public DateTime Loaded;
            public int Hours;
            // Fuer die grosse Ansicht: X 0..1, Y echter Wert
            public List<Point> Fine;
            public DateTime Start;       // UTC
            public double MinX, MaxX;
            public bool Steps;           // Einzelwerte, die bis zur naechsten Aenderung gelten
            public double Gap;           // groesserer Abstand = Luecke in der Statistik
        }

        static readonly Dictionary<string, Curve> cache = new Dictionary<string, Curve>();

        public static bool Wanted(Item i)
        {
            if (App.Me.Cfg.ChartHours == 0 || i.HideChart || !string.IsNullOrEmpty(i.Attribute)) return false;
            string d = i.Entity.Split('.')[0];
            if (d != "sensor" && d != "number" && d != "input_number") return false;
            return Format.Number(i, App.Me.Hub.Get(i.Entity)) != null;
        }

        public static string Label(int hours) { return hours >= 72 ? L.T("Letzte {0} Tage", hours / 24) : L.T("Letzte {0} Stunden", hours); }

        public static void Clear() { cache.Clear(); }

        // ids: mit Kennzeichen des Systems, alle aus diesem einen
        public static async Task<Dictionary<string, Curve>> Load(HaClient client, List<string> ids, int hours)
        {
            DateTime now = DateTime.UtcNow, start = now.AddHours(-hours);
            var result = new Dictionary<string, Curve>();
            var missing = new List<string>();
            foreach (string id in ids)
            {
                Curve c;
                if (cache.TryGetValue(id, out c) && c.Hours == hours && now - c.Loaded < TimeSpan.FromMinutes(5)) result[id] = c;
                else missing.Add(id);
            }

            List<string> stat = missing.Where(id => { EntityState s = client.Get(Hub.Plain(id)); return s != null && s.A("state_class") != null; }).ToList();
            if (stat.Count > 0)
            {
                var r = (Dict)await client.Call(new Dict {
                    { "type", "recorder/statistics_during_period" }, { "start_time", Iso(start) }, { "end_time", Iso(now) },
                    { "statistic_ids", stat.Select(Hub.Plain).ToList() }, { "period", hours > 24 ? "hour" : "5minute" }, { "types", new[] { "mean", "state" } } });
                int period = hours > 24 ? 3600 : 300;
                foreach (var kv in r)
                    Add(result, client, client.Full(kv.Key), start, now, hours, period, ((IEnumerable)kv.Value).Cast<Dict>().Select(d => Tuple.Create(Num(d, "start") / 1000 + period / 2, Num(d, "mean") ?? Num(d, "state"))));
            }

            List<string> rest = missing.Where(id => !result.ContainsKey(id)).ToList();
            if (rest.Count > 0)
            {
                var r = (Dict)await client.Call(new Dict {
                    { "type", "history/history_during_period" }, { "start_time", Iso(start) }, { "end_time", Iso(now) },
                    { "entity_ids", rest.Select(Hub.Plain).ToList() }, { "minimal_response", true }, { "no_attributes", true }, { "significant_changes_only", false } });
                foreach (var kv in r)
                    Add(result, client, client.Full(kv.Key), start, now, hours, 0, ((IEnumerable)kv.Value).Cast<Dict>().Select(d => Tuple.Create(Num(d, "lu") ?? Num(d, "lc"), Num(d, "s"))));
            }
            return result;
        }

        // Spitzen bleiben erhalten: je Abschnitt der kleinste, der groesste und der letzte Wert
        static List<Point> Thin(List<Point> pts)
        {
            return pts.GroupBy(p => (int)(p.X * 600)).SelectMany(g =>
            {
                List<Point> l = g.ToList();
                if (l.Count < 4) return l;
                double lo = l.Min(p => p.Y), hi = l.Max(p => p.Y);
                return new[] { l.First(p => p.Y == lo), l.First(p => p.Y == hi), l[l.Count - 1] }.Distinct().OrderBy(p => p.X).ToList();
            }).ToList();
        }

        // period: Sekunden je Statistikwert, 0 = Einzelwerte
        static void Add(Dictionary<string, Curve> result, HaClient client, string id, DateTime start, DateTime now, int hours, int period, IEnumerable<Tuple<double?, double?>> raw)
        {
            double t0 = Unix(start), span = Unix(now) - t0;
            List<Point> pts = raw.Where(p => p.Item1 != null && p.Item2 != null)
                .Select(p => new Point(Math.Max(0, Math.Min(1, (p.Item1.Value - t0) / span)), p.Item2.Value)).OrderBy(p => p.X).ToList();
            double? cur = Format.Number(new Item { Entity = id }, client.Get(Hub.Plain(id)));
            if (cur != null) pts.Add(new Point(1, cur.Value));  // bis zum jetzigen Wert zeichnen
            if (pts.Count < 2) return;
            double min = pts.Min(p => p.Y), max = pts.Max(p => p.Y);
            // Auf hoechstens 120 Punkte mitteln, mehr gibt die kleine Flaeche nicht her
            var slim = pts.GroupBy(p => (int)(p.X * 119)).Select(g => new Point(g.Average(p => p.X), g.Average(p => p.Y)));
            var c = new Curve
            {
                Min = min, Max = max, Loaded = now, Hours = hours, Start = start, Fine = Thin(pts), Steps = period == 0, Gap = 3.2 * period / span,
                MinX = pts.First(p => p.Y == min).X, MaxX = pts.First(p => p.Y == max).X
            };
            c.Points = slim.Select(p => new Point(p.X, max - min < 1e-9 ? 0.5 : (p.Y - min) / (max - min))).ToList();
            result[id] = cache[id] = c;
        }

        public static double? Num(Dict d, string key)
        {
            object o;
            double v;
            if (!d.TryGetValue(key, out o) || o == null) return null;
            return double.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out v)
                && !double.IsNaN(v) && !double.IsInfinity(v) ? v : (double?)null;
        }

        public static string Iso(DateTime t) { return t.ToString("yyyy-MM-ddTHH:mm:ss'+00:00'", CultureInfo.InvariantCulture); }
        static double Unix(DateTime t) { return (t - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }
    }
}
