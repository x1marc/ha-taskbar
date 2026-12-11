using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace HaTaskbar
{
    // Vorschlaege zum Anhaken, damit man nach der ersten Anmeldung nicht jedes Geraet einzeln suchen muss
    public class Suggest : StackPanel
    {
        const int Max = 5;  // je Art

        class Kind
        {
            public string Title, Icon;
            public int Ticked;                // so viele sind beim ersten Mal schon angehakt
            public bool Bar;                  // in die Taskleiste, sonst nur ins Aufklappfenster
            public Func<string, string, EntityState, bool> Fits;  // Bereich, device_class, Zustand
            public string Good = "^$", Bad = "^$";
        }

        static readonly Kind[] Kinds = {
            new Kind { Title = "Wetter", Icon = "cloud", Ticked = 1, Bar = true, Fits = (d, c, s) => d == "weather" && s.N("temperature") != null },
            new Kind { Title = "Temperatur", Icon = "temp", Ticked = 2, Bar = true, Fits = (d, c, s) => d == "sensor" && c == "temperature",
                Good = "wohn|living|aussen|außen|outdoor|outside|draußen|draussen|schlaf|bedroom|bad|bath|вітальн|надвор|вулиц|зовні|спальн|ванн",
                Bad = "cpu|prozessor|processor|chip|soc|gpu|disk|ssd|nvme|festplatte|board|router|fritz|device|gerät|geraet|batter|akku|inverter|wechselrichter|kühl|kuehl|kuhl|fridge|gefrier|freez|vorlauf|rücklauf|rucklauf|flow|boiler|warmwasser|water|dew|taupunkt|gefühlt|gefuhlt|feels|apparent|target|shelly|awtrix|forecast|vorhersage|процесор|диск|роутер|пристр|батаре|акумул|інвертор|холодильн|морозил|бойлер|точка роси|відчува|прогноз|\\b(soll|min|max)\\b" },
            new Kind { Title = "Strom", Icon = "bolt", Ticked = 1, Bar = true, Fits = (d, c, s) => d == "sensor" && c == "power",
                Good = "netz|grid|bezug|gesamt|total|haus|house|home|verbrauch|consumption|мереж|загальн|будин|дім|спожив", Bad = "\\b(min|max|limit|peak|rated)\\b" },
            new Kind { Title = "Luft", Icon = "leaf", Ticked = 1, Bar = true, Fits = (d, c, s) => d == "sensor" && (c == "carbon_dioxide" || c == "humidity"), Good = "co2|kohlendioxid|carbon|вуглекисл" },
            new Kind { Title = "Heizung", Icon = "temp", Ticked = 1, Fits = (d, c, s) => d == "climate" },
            new Kind { Title = "Licht", Icon = "bulb", Ticked = 3, Fits = (d, c, s) => d == "light", Bad = "\\bled\\b|status|indicator|display|індикатор|дисплей" },
            new Kind { Title = "Türen, Fenster und Tore", Icon = "lock", Ticked = 2,
                Fits = (d, c, s) => d == "lock" || d == "cover" && Gate(c) || d == "binary_sensor" && (c == "door" || c == "window" || c == "opening" || c == "garage_door"),
                Good = "haust|front|garage|eingang|entrance|вхідн|гараж" },
            new Kind { Title = "Rollläden", Icon = "home", Ticked = 1, Fits = (d, c, s) => d == "cover" && !Gate(c) },
            new Kind { Title = "Musik und Fernseher", Icon = "music", Ticked = 1, Fits = (d, c, s) => d == "media_player" },
            new Kind { Title = "Kameras", Icon = "camera", Ticked = 1, Fits = (d, c, s) => d == "camera", Bad = "\\b(map|karte|snapshot)\\b|roborock|vacuum|saug|пилосос|карта" } };

        static bool Gate(string c) { return c == "garage" || c == "gate" || c == "door"; }

        class Idea
        {
            public Item Item;
            public EntityState State;
            public string Room;
            public int Score;
        }

        readonly Config cfg = App.Me.Cfg;
        readonly bool first;
        readonly Action<List<Item>> done;  // leer = geschlossen, ohne etwas zu nehmen
        readonly List<KeyValuePair<CheckBox, Item>> rows = new List<KeyValuePair<CheckBox, Item>>();
        readonly List<Button> adders = new List<Button>();

        // first: noch keine Werte, das Passendste ist schon angehakt
        public Suggest(bool first, List<KeyValuePair<string, EntityState>> all, Dictionary<string, string> rooms, Action<List<Item>> done)
        {
            this.first = first;
            this.done = done;
            Margin = new Thickness(0, 4, 0, 20);
            var body = new StackPanel();
            foreach (Kind k in Kinds) AddKind(body, k, Find(k, all, rooms));
            if (rows.Count == 0)
            {
                Children.Add(SettingsWindow.Wrap(L.T("Keine weiteren Vorschläge. Suche oben nach dem Namen eines Geräts.")));
                return;
            }
            Children.Add(SettingsWindow.Wrap(L.T("Was möchtest du sehen? Messwerte kommen in die Taskleiste, alles andere ins Aufklappfenster. Das kannst du danach in der Liste ändern. Was hier fehlt, findest du über die Suche.")));
            Children.Add(Buttons());
            Children.Add(body);
            Children.Add(Buttons());
            Count();
        }

        IEnumerable<Idea> Find(Kind k, List<KeyValuePair<string, EntityState>> all, Dictionary<string, string> rooms)
        {
            var found = new List<Idea>();
            foreach (var e in all)
            {
                EntityState s = e.Value;
                string domain = e.Key.Split('.')[0], name = EntityDialog.NameOf(e.Key, s), room;
                if (s.State == "unavailable" || s.State == "unknown" || App.Me.Hub.IsMinor(e.Key)) continue;
                if (!k.Fits(domain, s.A("device_class") ?? "", s) || cfg.Items.Any(i => i.Entity == e.Key)) continue;
                var item = new Item { Entity = e.Key, Name = name, Icon = k.Icon, Bar = k.Bar };
                if (domain == "weather") { item.Attribute = "temperature"; item.Name = L.T("Draußen"); }
                else if (k.Bar && Format.Number(item, s) == null) continue;
                rooms.TryGetValue(e.Key, out room);
                if (domain == "weather") room = name;  // heissen sonst alle gleich
                // Unterstriche zaehlen sonst als Buchstaben
                string words = (Hub.Plain(e.Key) + " " + name).Replace('_', ' ').Replace('.', ' ');
                found.Add(new Idea { Item = item, State = s, Room = room,
                    Score = (room != null ? 2 : 0) + (Has(words, k.Good) ? 3 : 0) - (Has(words, k.Bad) ? 8 : 0) });
            }
            return found.OrderByDescending(i => i.Score).ThenBy(i => i.Item.Name, StringComparer.CurrentCultureIgnoreCase).Take(Max);
        }

        static bool Has(string text, string pattern) { return Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant); }

        void AddKind(StackPanel body, Kind k, IEnumerable<Idea> ideas)
        {
            int n = 0;
            foreach (Idea i in ideas)
            {
                if (n == 0)
                {
                    TextBlock head = App.Text(L.T(k.Title), 13, "Dim");
                    head.FontWeight = FontWeights.SemiBold;
                    head.Margin = new Thickness(0, 14, 0, 2);
                    body.Children.Add(head);
                }
                body.Children.Add(Row(i, first && n < k.Ticked && i.Score >= 0));
                n++;
            }
        }

        UIElement Row(Idea i, bool on)
        {
            var d = new DockPanel { MinHeight = 34 };
            var box = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            AutomationProperties.SetName(box, i.Item.Name);
            box.Checked += delegate { Count(); };
            box.Unchecked += delegate { Count(); };
            rows.Add(new KeyValuePair<CheckBox, Item>(box, i.Item));
            d.Children.Add(box);
            TextBlock v = App.Text(Format.Value(i.Item, i.State), 13, "Fg");
            v.MaxWidth = 160;
            DockPanel.SetDock(v, Dock.Right);
            d.Children.Add(v);
            TextBlock name = App.Text(i.Item.Name, 14, "Fg");
            name.MaxWidth = 360;
            name.ToolTip = App.Me.Hub.Label(i.Item.Entity);
            d.Children.Add(name);
            TextBlock where = App.Text(i.Room ?? App.Me.Hub.Place(i.Item.Entity) ?? "", 12, "Dim");
            where.Margin = new Thickness(10, 0, 10, 0);
            d.Children.Add(where);
            return d;
        }

        UIElement Buttons()
        {
            var add = new Button();
            add.SetResourceReference(StyleProperty, "Primary");
            add.Click += delegate { done(rows.Where(r => r.Key.IsChecked == true).Select(r => r.Value).ToList()); };
            adders.Add(add);
            var close = new Button { Content = L.T("Schließen"), Margin = new Thickness(8, 0, 0, 0) };
            close.Click += delegate { done(new List<Item>()); };
            var s = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            s.Children.Add(add);
            s.Children.Add(close);
            return s;
        }

        void Count()
        {
            int n = rows.Count(r => r.Key.IsChecked == true);
            foreach (Button b in adders)
            {
                b.Content = n == 1 ? L.T("1 Wert hinzufügen") : L.T("{0} Werte hinzufügen", n);
                b.IsEnabled = n > 0;
            }
        }
    }
}
