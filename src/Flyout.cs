using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace HaTaskbar
{
    using Dict = Dictionary<string, object>;

    // Aufklappfenster neben der Anzeige in der Taskleiste. Jede Zeile: Name | Mitte (Verlauf oder Regler) | Wert oder Bedienelement
    public partial class Flyout : Window
    {
        const double ChartW = 100, ChartH = 24;
        readonly List<Action> updaters = new List<Action>();
        readonly Dictionary<string, List<Action<History.Curve>>> charts = new Dictionary<string, List<Action<History.Curve>>>();
        readonly TextBlock status = App.Text("", 12, "Dim");
        readonly Action changed;
        readonly DispatcherTimer hoverDelay = new DispatcherTimer();
        readonly Dictionary<string, History.Curve> curves = new Dictionary<string, History.Curve>();
        Item hoverItem;
        Window preview;       // Kamerabild oder grosse Kurve neben dem Fenster
        double? cursor;       // Stelle der Maus auf der kleinen Kurve, 0..1
        LightColor openColor;
        bool closing, reset;
        readonly Rect area;   // des Bildschirms, ohne Taskleiste
        readonly Dock edge;   // Rand, an dem die Taskleiste steht

        public Flyout(Rect bar, Dock edge, Rect area)
        {
            this.area = area;
            this.edge = edge;
            Config cfg = App.Me.Cfg;
            Title = "Home Assistant";
            App.Float(this, false);
            SizeToContent = SizeToContent.Height;
            Width = cfg.PanelWidth == "s" ? 340 : cfg.PanelWidth == "l" ? 500 : 410;
            MaxHeight = Math.Max(200, edge == Dock.Bottom ? bar.Top - area.Top - 20 : edge == Dock.Top ? area.Bottom - bar.Bottom - 20 : area.Height - 16);
            Left = edge == Dock.Left ? bar.Right + 8 : edge == Dock.Right ? bar.Left - Width - 8 : Math.Max(area.Left + 8, Math.Min(bar.Left, area.Right - Width - 8));
            Action place = delegate
            {
                double h = ActualHeight > 0 ? ActualHeight : 400;
                Top = edge == Dock.Bottom ? bar.Top - h - 8 : edge == Dock.Top ? bar.Bottom + 8 : Math.Max(area.Top + 8, Math.Min(bar.Top, area.Bottom - h - 8));
            };
            place();
            SizeChanged += delegate { place(); };

            list = new StackPanel { Margin = new Thickness(8, 8, 8, 8) };
            List<Item> all = cfg.Items.Where(it => !it.HidePanel).ToList();
            foreach (Item i in all.Where(it => it.Group == null)) list.Children.Add(Row(i));
            foreach (Group g in cfg.Groups)
            {
                List<Item> mine = all.Where(it => it.Group == g.Name).ToList();
                if (mine.Count > 0) AddGroup(list, g, mine);
            }

            var open = new Button { Content = L.T("Home Assistant öffnen") };
            open.SetResourceReference(StyleProperty, "Quiet");
            open.Click += delegate
            {
                var doors = App.Me.Doors().ToList();
                if (doors.Count == 1) { doors[0].Value(); Finish(); return; }
                var m = new ContextMenu { PlacementTarget = open, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
                foreach (var door in doors)
                {
                    Action go = door.Value;
                    var entry = new MenuItem { Header = door.Key };
                    entry.Click += delegate { go(); Finish(); };
                    m.Items.Add(entry);
                }
                m.IsOpen = true;
            };
            var set = new Button { Content = L.T("Einstellungen") };
            set.SetResourceReference(StyleProperty, "Quiet");
            set.Click += delegate { Finish(); App.Me.OpenSettings(); };
            var find = new Button { Content = App.IconText("\uE721", 13, "Fg"), ToolTip = L.T("Schnellsuche") };
            find.SetResourceReference(StyleProperty, "Quiet");
            AutomationProperties.SetName(find, L.T("Schnellsuche"));
            find.Click += delegate { Finish(); App.Me.OpenSearch(); };
            var foot = new DockPanel { Margin = new Thickness(8, 6, 8, 6), LastChildFill = false };
            DockPanel.SetDock(set, Dock.Right);
            foot.Children.Add(set);
            DockPanel.SetDock(find, Dock.Right);
            foot.Children.Add(find);
            SetUpNews();
            DockPanel.SetDock(bell, Dock.Right);
            foot.Children.Add(bell);
            foot.Children.Add(open);
            var footLine = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = foot };
            footLine.SetResourceReference(Border.BorderBrushProperty, "Line");

            status.Margin = new Thickness(16, 0, 16, 8);
            status.TextWrapping = TextWrapping.Wrap;
            var dock = new DockPanel();
            DockPanel.SetDock(footLine, Dock.Bottom);
            DockPanel.SetDock(status, Dock.Bottom);
            dock.Children.Add(footLine);
            dock.Children.Add(status);
            DockPanel.SetDock(newsHead, Dock.Top);
            dock.Children.Add(newsHead);
            scroll.Content = list;
            dock.Children.Add(scroll);

            Content = App.Frame(dock);

            hoverDelay.Tick += delegate { hoverDelay.Stop(); ShowPreview(); };
            changed = delegate { Dispatcher.BeginInvoke(new Action(Update)); };
            App.Me.Hub.Changed += changed;
            Closing += delegate { closing = true; };
            Closed += delegate { App.Me.Hub.Changed -= changed; HidePreview(); };
            // Verzoegert: Schliessen mitten im Fensterwechsel naehme dem angeklickten Fenster den Fokus wieder weg
            Deactivated += delegate { Dispatcher.BeginInvoke(new Action(Finish)); };
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) Finish(); };
            Update();
            LoadCharts();
        }

        // Schliessen loest selbst Deactivated aus; ein zweites Close() waere ein Fehler
        void Finish() { if (!closing) Close(); }

        void Update()
        {
            if (closing) return;
            foreach (Action a in updaters) a();
            var big = preview as ChartWindow;
            if (big != null) big.Refresh();
            ShowStatus(App.Me.Hub.Trouble() ?? "");
        }

        void ShowStatus(string s)
        {
            status.Text = s;
            status.Visibility = s == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        async void Call(string domain, string service, string entity, Dict data)
        {
            string err = null;
            try { await App.Me.Hub.CallService(domain, service, entity, data); }
            catch (Exception e) { err = L.T("Nicht ausgeführt: ") + e.Message; }
            if (err == null || closing) return;  // den neuen Zustand meldet Home Assistant selbst
            ForceUpdate();
            ShowStatus(err);
        }

        // Bedienelemente auf den echten Zustand zuruecksetzen
        void ForceUpdate()
        {
            reset = true;
            Update();
            reset = false;
        }

        static EntityState State(Item i) { return App.Me.Hub.Get(i.Entity); }

        static bool Usable(EntityState s) { return s != null && s.Usable; }

        // ---------- Gruppen ----------

        // Ueberschrift zum Auf- und Zuklappen. Zugeklappt zeigt sie, was gerade warnt, damit nichts untergeht.
        void AddGroup(StackPanel list, Group g, List<Item> mine)
        {
            TextBlock arrow = App.IconText("\uE70D", 10, "Dim"), name = App.Text(g.Name, 13, "Dim"), worst = App.Text("", 13, "Fg");
            arrow.Width = 20;
            name.FontWeight = worst.FontWeight = FontWeights.SemiBold;
            worst.MaxWidth = 200;
            var d = new DockPanel();
            DockPanel.SetDock(worst, Dock.Right);
            d.Children.Add(worst);
            d.Children.Add(arrow);
            d.Children.Add(name);
            var head = new Button { Content = d, HorizontalContentAlignment = HorizontalAlignment.Stretch, MinHeight = 32, Margin = new Thickness(0, list.Children.Count > 0 ? 4 : 0, 0, 0) };
            head.SetResourceReference(StyleProperty, "Quiet");
            var body = new StackPanel();
            foreach (Item i in mine) body.Children.Add(Row(i));
            Action show = delegate
            {
                ShowIf(body, !g.Closed);
                arrow.Text = g.Closed ? "\uE76C" : "\uE70D";
                AutomationProperties.SetName(head, g.Name + ", " + (g.Closed ? L.T("zugeklappt") : L.T("aufgeklappt")));
                Item bad = g.Closed ? mine.OrderByDescending(i => Format.Level(i, State(i)) ?? 0).First() : null;
                bool warns = bad != null && (Format.Level(bad, State(bad)) ?? 0) > 0;
                ShowIf(worst, warns);
                if (!warns) return;
                worst.Text = (bad.Name ?? bad.Entity) + " " + Format.Value(bad, State(bad));
                ColorChoice.Apply(worst, TextBlock.ForegroundProperty, Format.Brush(bad, State(bad)));
            };
            head.Click += delegate
            {
                g.Closed = !g.Closed;
                show();
                App.Me.Cfg.Save();
            };
            updaters.Add(show);
            list.Children.Add(head);
            list.Children.Add(body);
        }

        // ---------- Zeilen ----------

        UIElement Row(Item i)
        {
            string domain = i.Entity.Split('.')[0];
            bool attr = !string.IsNullOrEmpty(i.Attribute);  // Attribute (z. B. Helligkeit) werden angezeigt, nicht geschaltet
            FrameworkElement ctl, middle = null;
            bool cam = Format.IsCamera(i), big = false;
            LightColor color = null;
            TextBlock title = null;
            FrameworkElement sub = null;  // zweite Zeile unter dem Namen
            if (domain == "climate")
            {
                ctl = Climate(i, out middle);
                sub = ModeLine(i, L.T("Betriebsart"), "hvac_modes", s => s.State, m => Call("climate", "set_hvac_mode", i.Entity, new Dict { { "hvac_mode", m } }));
            }
            else if (cam) ctl = OpenCamera(i);
            else if (!attr && (domain == "light" || domain == "switch" || domain == "input_boolean" || domain == "fan"))
            {
                ctl = Toggle(i, domain);
                if (domain == "light")
                {
                    color = Colored(i);
                    var both = new StackPanel { Orientation = Orientation.Horizontal };
                    color.Dot.Margin = new Thickness(0, 0, 6, 0);
                    both.Children.Add(color.Dot);
                    both.Children.Add(Dimmer(i));
                    middle = both;
                }
                else if (domain == "fan")
                {
                    middle = FanSpeed(i);
                    sub = ModeLine(i, L.T("Programm"), "preset_modes", s => s.A("preset_mode"), m => Call("fan", "set_preset_mode", i.Entity, new Dict { { "preset_mode", m } }));
                }
            }
            else if (!attr && domain == "cover") ctl = Cover(i, out middle);
            else if (!attr && domain == "media_player") { ctl = Media(i, out middle, out title); sub = title; }
            else if (!attr && domain == "lock") ctl = Lock(i, out middle);
            else if (!attr && domain == "vacuum") ctl = Vacuum(i, out middle);
            else if (!attr && (domain == "select" || domain == "input_select")) ctl = Select(i, domain);
            else if (!attr && (domain == "number" || domain == "input_number"))
            {
                ctl = Number(i, domain, out middle);
                // Statt der kleinen Kurve steht hier der Regler, die grosse gibt es weiterhin
                big = History.Wanted(i) && App.Me.Cfg.BigChart != "off";
                if (big && !charts.ContainsKey(i.Entity)) charts[i.Entity] = new List<Action<History.Curve>>();
            }
            else if (!attr && (domain == "scene" || domain == "script" || domain == "button" || domain == "input_button")) ctl = Run(i, domain);
            else
            {
                ctl = Reading(i);
                if (History.Wanted(i)) { middle = Chart(i); big = App.Me.Cfg.BigChart != "off"; }
            }

            var row = new DockPanel { MinHeight = 36 };
            ctl.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(ctl, Dock.Right);
            row.Children.Add(ctl);
            if (middle != null)
            {
                middle.VerticalAlignment = VerticalAlignment.Center;
                middle.Margin = new Thickness(0, 0, 12, 0);
                DockPanel.SetDock(middle, Dock.Right);
                row.Children.Add(middle);
            }
            TextBlock icon = App.IconText(Format.Glyph(i), 16, "Fg");
            icon.Margin = new Thickness(0, 0, 10, 0);
            row.Children.Add(icon);
            TextBlock n = App.Text(i.Name ?? i.Entity, 14, "Fg");
            n.Margin = new Thickness(0, 0, 12, 0);
            if (!cam && !big) n.ToolTip = i.Name;
            if (sub == null) row.Children.Add(n);
            else
            {
                var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 0, 3) };
                sub.Margin = new Thickness(title != null ? 0 : -4, 0, 12, 0);  // der Knopf hat links einen Rand
                lines.Children.Add(n);
                lines.Children.Add(sub);
                row.Children.Add(lines);
            }

            var box = new Border { Child = row, Padding = new Thickness(8, 0, 8, 0), CornerRadius = new CornerRadius(4), Background = Brushes.Transparent };
            if (cam || big)
            {
                box.MouseEnter += delegate
                {
                    box.SetResourceReference(Border.BackgroundProperty, "Hover");
                    hoverItem = i;
                    hoverDelay.Stop();
                    hoverDelay.Interval = TimeSpan.FromMilliseconds(cam ? 250 : App.Me.Cfg.ChartDelay.Value);
                    hoverDelay.Start();
                };
                box.MouseLeave += delegate { box.Background = Brushes.Transparent; HidePreview(); };
            }
            if (cam)
            {
                box.Cursor = Cursors.Hand;
                box.MouseLeftButtonUp += delegate { Pin(i); };
            }
            if (color == null) return box;
            var group = new StackPanel();
            group.Children.Add(box);
            group.Children.Add(color.Panel);
            return group;
        }

        LightColor Colored(Item i)
        {
            var c = new LightColor(i.Name ?? i.Entity, () => State(i), Usable, d => Call("light", "turn_on", i.Entity, d));
            c.Opening += delegate
            {
                if (openColor != null && openColor != c) openColor.Hide();
                openColor = c;
            };
            Closing += delegate { c.Stop(); };
            updaters.Add(delegate { c.Update(reset); });
            return c;
        }

        FrameworkElement Toggle(Item i, string domain)
        {
            var sw = new CheckBox();
            AutomationProperties.SetName(sw, i.Name ?? i.Entity);
            // Gezielt ein/aus statt "toggle": ein veralteter Stand kann so nichts verkehrt herum schalten
            bool updating = false;
            RoutedEventHandler h = delegate { if (!updating) Call(domain, sw.IsChecked == true ? "turn_on" : "turn_off", i.Entity, null); };
            sw.Checked += h;
            sw.Unchecked += h;
            EntityState shown = null;
            updaters.Add(delegate
            {
                EntityState s = State(i);
                sw.IsEnabled = Usable(s);
                sw.ToolTip = s == null || s.State == "unavailable" ? L.T("Nicht verfügbar") : null;
                // Meldungen anderer Entitaeten sollen einen gerade geklickten Schalter nicht zurueckspringen lassen
                if (!reset && s != null && s == shown) return;
                shown = s;
                updating = true;
                sw.IsChecked = s != null && s.State == "on";
                updating = false;
            });
            return sw;
        }

        FrameworkElement Climate(Item i, out FrameworkElement middle)
        {
            string name = i.Name ?? i.Entity;
            TextBlock now = App.Text("", 13, "Dim");
            now.ToolTip = L.T("Gemessene Temperatur");
            middle = now;
            TextBlock target = App.Text("", 14, "Fg");
            target.FontWeight = FontWeights.SemiBold;
            target.TextAlignment = TextAlignment.Center;
            target.MinWidth = 50;
            target.ToolTip = L.T("Solltemperatur");
            var minus = new Button { Content = "−", Width = 30, Padding = new Thickness(0, 3, 0, 3) };
            var plus = new Button { Content = "+", Width = 30, Padding = new Thickness(0, 3, 0, 3) };
            AutomationProperties.SetName(minus, L.T("{0} kälter", name));
            AutomationProperties.SetName(plus, L.T("{0} wärmer", name));
            double? wanted = null;  // geklickt, aber von Home Assistant noch nicht bestaetigt
            var send = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            var settle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            send.Tick += delegate
            {
                send.Stop();
                if (wanted != null) Call("climate", "set_temperature", i.Entity, new Dict { { "temperature", wanted.Value } });
            };
            settle.Tick += delegate { settle.Stop(); wanted = null; if (!closing) Update(); };
            Action<int> step = dir =>
            {
                EntityState s = State(i);
                double? t = wanted ?? (s == null ? null : s.N("temperature"));
                if (t == null) return;
                double size = s.N("target_temp_step") ?? 0.5;
                double v = Math.Round((t.Value + dir * size) / size) * size;
                wanted = Math.Round(Math.Max(s.N("min_temp") ?? 5, Math.Min(s.N("max_temp") ?? 35, v)), 2);
                send.Stop(); send.Start();
                settle.Stop(); settle.Start();
                Update();
            };
            minus.Click += delegate { step(-1); };
            plus.Click += delegate { step(1); };
            // Eine schon geklickte Temperatur geht beim Schliessen des Fensters nicht verloren
            Closing += delegate
            {
                if (send.IsEnabled && wanted != null) Call("climate", "set_temperature", i.Entity, new Dict { { "temperature", wanted.Value } });
                send.Stop(); settle.Stop();
            };
            updaters.Add(delegate
            {
                EntityState s = State(i);
                double? t = s == null ? null : s.N("temperature");
                double? cur = s == null ? null : s.N("current_temperature");
                if (reset || (wanted != null && t != null && Math.Abs(t.Value - wanted.Value) < 0.01)) wanted = null;
                bool usable = Usable(s) && t != null && s.State != "off";
                minus.IsEnabled = plus.IsEnabled = usable;
                now.Text = cur == null ? "" : Temp(cur.Value);
                target.Text = s != null && s.State == "off" ? L.T("Aus") : (wanted ?? t) == null ? "–" : Temp((wanted ?? t).Value);
                target.Opacity = wanted == null ? 1 : 0.6;
            });
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(minus);
            p.Children.Add(target);
            p.Children.Add(plus);
            return p;
        }

        static string Temp(double v) { return v.ToString("0.0", L.Culture).Replace('-', '−') + "°"; }

        FrameworkElement Run(Item i, string domain)
        {
            var b = new Button { Content = L.T("Ausführen"), Padding = new Thickness(10, 3, 10, 3) };
            AutomationProperties.SetName(b, L.T("{0} ausführen", i.Name ?? i.Entity));
            b.Click += delegate { Call(domain, HaClient.Trigger(domain), i.Entity, null); };
            updaters.Add(delegate { b.IsEnabled = Usable(State(i)); });
            return b;
        }

        FrameworkElement Reading(Item i)
        {
            TextBlock v = App.Text("", 14, "Fg");
            v.FontWeight = FontWeights.SemiBold;
            v.TextAlignment = TextAlignment.Right;
            v.MinWidth = 72;  // damit die Verlaufskurven untereinander stehen
            v.MaxWidth = 170;
            updaters.Add(delegate
            {
                EntityState s = State(i);
                v.Text = Format.Value(i, s);
                ColorChoice.Apply(v, TextBlock.ForegroundProperty, Format.Brush(i, s));
            });
            return v;
        }

        // ---------- Verlauf ----------

        FrameworkElement Chart(Item i)
        {
            var line = new Polyline { StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round };
            ColorChoice.Apply(line, Shape.StrokeProperty, Format.ChartColor(i));
            var box = new Canvas { Width = ChartW, Height = ChartH, Background = Brushes.Transparent };
            box.Children.Add(line);
            bool big = App.Me.Cfg.BigChart != "off";
            if (big)
            {
                box.MouseMove += delegate(object s, MouseEventArgs e) { MoveCursor(Math.Max(0, Math.Min(1, e.GetPosition(box).X / ChartW))); };
                box.MouseLeave += delegate { MoveCursor(null); };
            }
            List<Action<History.Curve>> l;
            if (!charts.TryGetValue(i.Entity, out l)) charts[i.Entity] = l = new List<Action<History.Curve>>();
            l.Add(curve =>
            {
                line.Points = new PointCollection(curve.Points.Select(p => new Point(p.X * ChartW, 2 + (1 - p.Y) * (ChartH - 4))));
                EntityState s = State(i);
                if (s != null && !big) box.ToolTip = L.T("{0}: {1} bis {2}", History.Label(App.Me.Cfg.ChartHours), Format.Value(i, s.With(curve.Min)), Format.Value(i, s.With(curve.Max)));
            });
            return box;
        }

        // Jedes System fuer sich: ein langsames haelt die anderen nicht auf
        void LoadCharts()
        {
            foreach (var g in charts.Keys.GroupBy(App.Me.Hub.Of).ToList()) if (g.Key != null) LoadCharts(g.Key, g.ToList());
        }

        async void LoadCharts(HaClient from, List<string> ids)
        {
            try
            {
                var loaded = await History.Load(from, ids, App.Me.Cfg.ChartHours);
                if (closing) return;
                foreach (var c in loaded)
                {
                    curves[c.Key] = c.Value;
                    if (charts.ContainsKey(c.Key)) foreach (var draw in charts[c.Key]) draw(c.Value);
                }
                if (hoverItem != null && preview == null && !hoverDelay.IsEnabled) ShowPreview();  // die Maus war schneller
            }
            catch (Exception) { }  // ohne Verlauf bleibt der Platz leer, die Werte stehen trotzdem da
        }

        void MoveCursor(double? x)
        {
            cursor = x;
            var big = preview as ChartWindow;
            if (big != null) big.PointAt(x);
        }

        // ---------- Kamera und grosse Kurve ----------

        FrameworkElement OpenCamera(Item i)
        {
            var b = new Button { Content = App.Text(L.T("Bild öffnen"), 13, "Dim"), Margin = new Thickness(0, 0, -8, 0), Padding = new Thickness(8, 3, 8, 3) };
            b.SetResourceReference(StyleProperty, "Quiet");
            AutomationProperties.SetName(b, L.T("Bild öffnen ") + (i.Name ?? i.Entity));
            b.Click += delegate { Pin(i); };
            return b;
        }

        // Aus dem fluechtigen Bild wird ein Fenster, das stehen bleibt
        void Pin(Item i)
        {
            HidePreview();
            App.Me.Notifier.TogglePinned(i);
        }

        void ShowPreview()
        {
            if (closing || hoverItem == null || App.Me.Notifier.IsPinned(hoverItem)) return;
            bool chart = charts.ContainsKey(hoverItem.Entity);
            History.Curve curve = null;
            if (chart && !curves.TryGetValue(hoverItem.Entity, out curve)) return;
            string size = App.Me.Cfg.BigChart;
            double wish = !chart ? App.Me.Cfg.CameraWidth : size == "s" ? 420 : size == "l" ? 800 : 580;
            double rightRoom = area.Right - (Left + ActualWidth) - 16, leftRoom = Left - area.Left - 16;
            bool right = rightRoom >= wish || rightRoom >= leftRoom;
            double width = Math.Max(240, Math.Min(wish, Math.Max(rightRoom, leftRoom)));
            Action<Window> place = w =>
            {
                w.Left = right ? Left + ActualWidth + 8 : Left - w.ActualWidth - 8;
                w.Top = Math.Max(area.Top + 8, edge == Dock.Bottom ? Top + ActualHeight - w.ActualHeight : Math.Min(Top, area.Bottom - w.ActualHeight - 8));
            };
            if (preview != null) preview.Close();
            if (chart)
            {
                var big = new ChartWindow(hoverItem, curve, Format.ChartColor(hoverItem), width, place);
                big.PointAt(cursor);
                preview = big;
            }
            else preview = new CameraWindow(hoverItem, width, place) { IsHitTestVisible = false };
            preview.Show();
        }

        void HidePreview()
        {
            hoverDelay.Stop();
            hoverItem = null;
            if (preview != null) preview.Close();
            preview = null;
        }
    }
}
