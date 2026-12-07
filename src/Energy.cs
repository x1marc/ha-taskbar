using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace HaTaskbar
{
    using Dict = Dictionary<string, object>;

    // Was im Energie-Dashboard von Home Assistant eingetragen ist
    public class EnergySources
    {
        public readonly List<string> Solar = new List<string>(), Grid = new List<string>();        // Leistung, mit Kennzeichen des Systems
        public readonly List<string> SolarDay = new List<string>(), GridDay = new List<string>();  // Zaehler, ohne

        public static async Task<EnergySources> Load(HaClient client)
        {
            var r = new EnergySources();
            var prefs = (Dict)await client.Call(new Dict { { "type", "energy/get_prefs" } });
            foreach (Dict s in Dicts(prefs, "energy_sources"))
            {
                object type;
                s.TryGetValue("type", out type);
                bool solar = "solar".Equals(type);
                if (!solar && !"grid".Equals(type)) continue;
                // Beim Netz steckten die Angaben frueher in Listen: flow_from fuer die Zaehler, power fuer die Leistung
                foreach (Dict d in new[] { s }.Concat(Dicts(s, "flow_from"))) Add(solar ? r.SolarDay : r.GridDay, d, "stat_energy_from", null);
                foreach (Dict d in new[] { s }.Concat(Dicts(s, "power"))) Add(solar ? r.Solar : r.Grid, d, "stat_rate", client);
            }
            return r;
        }

        static IEnumerable<Dict> Dicts(Dict d, string key)
        {
            object o;
            return d.TryGetValue(key, out o) && o is IEnumerable && !(o is string) ? ((IEnumerable)o).OfType<Dict>().ToList() : new List<Dict>();
        }

        // client: nur echte Sensoren, denn deren Zustand wird abonniert
        static void Add(List<string> to, Dict d, string key, HaClient client)
        {
            object o;
            string id = d.TryGetValue(key, out o) ? o as string : null;
            if (string.IsNullOrEmpty(id) || (client != null && !id.StartsWith("sensor.", StringComparison.Ordinal))) return;
            if (client != null) id = client.Full(id);
            if (!to.Contains(id)) to.Add(id);
        }
    }

    // Energiebild im Aufklappfenster: Solar → Haus ↔ Netz. Den Verbrauch im Haus rechnet es aus.
    public class EnergyView : StackPanel
    {
        static double[] day;       // heute erzeugt, heute aus dem Netz
        static string dayOf;
        static DateTime dayLoaded;

        readonly Config cfg = App.Me.Cfg;
        readonly TextBlock message = App.Text("", 12, "Dim"), share = App.Text("", 12, "Fg");
        readonly TextBlock solarValue = Value(), houseValue = Value(), gridValue = Value(), gridName = App.Text("", 12, "Dim");
        readonly TextBlock made = App.Text("", 12, "Dim"), bought = App.Text("", 12, "Dim");
        readonly Line solarFlow = Flow(), gridFlow = Flow();
        readonly ColumnDefinition own = new ColumnDefinition(), other = new ColumnDefinition();
        readonly DockPanel today = new DockPanel { Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        int direction;

        public static bool Ready(Config c) { return c.Energy && c.EnergySolar.Count > 0 && c.EnergyGrid.Count > 0; }

        public EnergyView()
        {
            Margin = new Thickness(8, 4, 8, 10);
            TextBlock title = App.Text(L.T("Energie"), 13, "Dim");
            title.FontWeight = FontWeights.SemiBold;
            Children.Add(Pair(title, message));

            var g = new Grid { Margin = new Thickness(0, 10, 0, 10) };
            for (int n = 0; n < 5; n++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = n % 2 == 0 ? new GridLength(88) : new GridLength(1, GridUnitType.Star) });
            for (int n = 0; n < 3; n++) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Place(g, Circle("", "Yellow"), 0, 0);
            Place(g, Circle("", "Fg"), 0, 2);
            Place(g, Circle("", "Blue"), 0, 4);
            foreach (int c in new[] { 1, 3 })
            {
                var track = new Line { X2 = 1, Stretch = Stretch.Fill, StrokeThickness = 2 };
                track.SetResourceReference(Shape.StrokeProperty, "Sep");
                Place(g, Reach(track), 0, c);
                Place(g, Reach(c == 1 ? solarFlow : gridFlow), 0, c);
            }
            solarFlow.SetResourceReference(Shape.StrokeProperty, "Yellow");
            Run(solarFlow, 1);
            Place(g, solarValue, 1, 0);
            Place(g, houseValue, 1, 2);
            Place(g, gridValue, 1, 4);
            Place(g, App.Text("Solar", 12, "Dim"), 2, 0);
            Place(g, App.Text(L.T("Haus"), 12, "Dim"), 2, 2);
            Place(g, gridName, 2, 4);
            Children.Add(g);

            Children.Add(Pair(App.Text(L.T("Eigener Strom im Haus"), 12, "Dim"), share));
            var bar = new Grid { Height = 6, Margin = new Thickness(0, 5, 0, 0) };
            bar.ColumnDefinitions.Add(own);
            bar.ColumnDefinitions.Add(other);
            Place(bar, Part("Yellow"), 0, 0);
            Place(bar, Part("Blue"), 0, 1);
            Children.Add(bar);

            DockPanel.SetDock(bought, Dock.Right);
            today.Children.Add(bought);
            today.Children.Add(made);
            Children.Add(today);
            LoadDay();
        }

        // ---------- Aufbau ----------

        static DockPanel Pair(TextBlock left, TextBlock right)
        {
            var d = new DockPanel();
            right.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(right, Dock.Right);
            d.Children.Add(right);
            d.Children.Add(left);
            return d;
        }

        static TextBlock Value()
        {
            TextBlock t = App.Text("–", 15, "Fg");
            t.FontWeight = FontWeights.SemiBold;
            t.Margin = new Thickness(0, 4, 0, 0);
            return t;
        }

        static void Place(Grid g, FrameworkElement e, int row, int column)
        {
            if (e is TextBlock) e.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetRow(e, row);
            Grid.SetColumn(e, column);
            g.Children.Add(e);
        }

        static Border Circle(string glyph, string color)
        {
            TextBlock icon = App.IconText(glyph, 20, color);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            var b = new Border { Width = 46, Height = 46, CornerRadius = new CornerRadius(23), BorderThickness = new Thickness(2), Child = icon };
            b.SetResourceReference(Border.BackgroundProperty, "Card");
            b.SetResourceReference(Border.BorderBrushProperty, color);
            return b;
        }

        static Border Part(string color)
        {
            var b = new Border { CornerRadius = new CornerRadius(3), Margin = new Thickness(1, 0, 1, 0) };
            b.SetResourceReference(Border.BackgroundProperty, color);
            return b;
        }

        // Die Spalten der Kreise sind breiter als die Kreise: bis kurz davor zeichnen
        static Line Reach(Line l)
        {
            l.Margin = new Thickness(-17, 0, -17, 0);
            l.VerticalAlignment = VerticalAlignment.Center;
            return l;
        }

        static Line Flow()
        {
            return new Line { X2 = 1, Stretch = Stretch.Fill, StrokeThickness = 4, StrokeDashCap = PenLineCap.Round, StrokeDashArray = new DoubleCollection { 0.01, 3.49 } };
        }

        // Punkte wandern in Flussrichtung: 1 = nach rechts, -1 = nach links
        static void Run(Line l, int way)
        {
            if (!SystemParameters.ClientAreaAnimation) return;  // in Windows abgeschaltet
            var a = new DoubleAnimation(way > 0 ? 3.5 : 0, way > 0 ? 0 : 3.5, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(a, 24);
            l.BeginAnimation(Shape.StrokeDashOffsetProperty, a);
        }

        // ---------- Werte ----------

        // Summe in Watt. null = mindestens ein Wert ist unbekannt. idle: abgemeldete Geraete zaehlen als 0.
        static double? Sum(List<string> ids, bool idle)
        {
            double sum = 0;
            foreach (string id in ids)
            {
                EntityState s = App.Me.Hub.Get(id);
                double? v = Format.Number(new Item { Entity = id }, s);
                if (v == null && idle && s != null) continue;
                if (v == null) return null;
                string unit = s.A("unit_of_measurement");
                sum += v.Value * (unit == "kW" ? 1000 : unit == "MW" ? 1000000 : 1);
            }
            return sum;
        }

        static string Show(double? v, string unit)
        {
            if (v == null) return "–";
            return Format.Value(new Item { Entity = "sensor.x" }, new EntityState { Attr = new Dict { { "unit_of_measurement", unit } } }.With(v.Value));
        }

        public void Update()
        {
            // Viele Wechselrichter melden sich nachts ab, das heisst dann: keine Sonne
            double? solar = Sum(cfg.EnergySolar, true), grid = Sum(cfg.EnergyGrid, false);
            if (solar != null) solar = Math.Max(0, solar.Value);  // ihr eigener kleiner Verbrauch zaehlt zum Haus
            if (grid >= 0 && cfg.EnergyExport.Count > 0) grid -= Sum(cfg.EnergyExport, false);
            double? house = solar + grid;
            if (house < 0) house = 0;  // die Messwerte kommen nicht gleichzeitig an
            int way = grid == null || Math.Round(grid.Value) == 0 ? 0 : grid > 0 ? -1 : 1;

            Opacity = cfg.EnergySolar.Concat(cfg.EnergyGrid).All(id => App.Me.Hub.Status(id) == Link.Online) ? 1 : 0.45;
            solarValue.Text = Show(solar, "W");
            houseValue.Text = Show(house, "W");
            gridValue.Text = Show(grid == null ? null : (double?)Math.Abs(grid.Value), "W");
            gridName.Text = way < 0 ? L.T("Netzbezug") : way > 0 ? L.T("Einspeisung") : L.T("Netz");
            message.Text = way < 0 ? L.T("{0} kommen aus dem Netz", gridValue.Text) : way > 0 ? L.T("{0} gehen ins Netz", gridValue.Text) : "";
            solarFlow.Visibility = solar >= 1 ? Visibility.Visible : Visibility.Hidden;
            gridFlow.Visibility = way != 0 ? Visibility.Visible : Visibility.Hidden;
            if (way != 0 && way != direction)
            {
                direction = way;
                gridFlow.SetResourceReference(Shape.StrokeProperty, way > 0 ? "Yellow" : "Blue");
                Run(gridFlow, way);
            }

            double? part = house == null || house < 1 ? (double?)null : Math.Max(0, Math.Min(1, 1 - Math.Max(0, grid.Value) / house.Value));
            share.Text = part == null ? "–" : Math.Round(part.Value * 100) + " %";
            own.Width = new GridLength(part ?? 0, GridUnitType.Star);
            other.Width = new GridLength(part == null ? 1 : 1 - part.Value, GridUnitType.Star);
        }

        // Aus den Zaehlern des Energie-Dashboards. Gibt es dort keine, fehlt die Zeile.
        async void LoadDay()
        {
            HaClient client = App.Me.Hub.Of(cfg.EnergySolar[0]);
            if (client == null) return;
            string key = client.Home.Id + DateTime.Today.ToString("yyyyMMdd");
            if (dayOf == key) ShowDay();  // bis die neuen Werte da sind
            if (dayOf == key && DateTime.UtcNow - dayLoaded < TimeSpan.FromMinutes(5)) return;
            try
            {
                EnergySources e = await EnergySources.Load(client);
                List<string> ids = e.SolarDay.Concat(e.GridDay).ToList();
                if (ids.Count == 0) return;
                var r = (Dict)await client.Call(new Dict {
                    { "type", "recorder/statistics_during_period" }, { "start_time", History.Iso(DateTime.Today.ToUniversalTime()) }, { "end_time", History.Iso(DateTime.UtcNow) },
                    { "statistic_ids", ids }, { "period", "5minute" }, { "types", new[] { "change" } }, { "units", new Dict { { "energy", "kWh" } } } });
                Func<List<string>, double> sum = l => l.Where(r.ContainsKey).Sum(id => ((IEnumerable)r[id]).Cast<Dict>().Sum(d => History.Num(d, "change") ?? 0));
                day = new[] { e.SolarDay.Any(r.ContainsKey) ? sum(e.SolarDay) : double.NaN, e.GridDay.Any(r.ContainsKey) ? sum(e.GridDay) : double.NaN };
                dayOf = key;
                dayLoaded = DateTime.UtcNow;
                ShowDay();
            }
            catch (Exception) { }  // kein Energie-Dashboard eingerichtet oder keine Verbindung
        }

        void ShowDay()
        {
            made.Text = double.IsNaN(day[0]) ? "" : L.T("Heute erzeugt: {0}", Show(day[0], "kWh"));
            bought.Text = double.IsNaN(day[1]) ? "" : L.T("Heute aus dem Netz: {0}", Show(day[1], "kWh"));
            today.Visibility = made.Text + bought.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
