using System;
using System.Collections.Generic;
using System.Globalization;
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

    // Aufklappfenster ueber der Taskleiste. Jede Zeile: Name | Mitte (Verlauf oder Regler) | Wert oder Bedienelement
    public class Flyout : Window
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

        public Flyout(double x, double barTop)
        {
            Config cfg = App.Me.Cfg;
            Title = "Home Assistant";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            FontFamily = App.Ui;
            UseLayoutRounding = true;
            SizeToContent = SizeToContent.Height;
            Width = cfg.PanelWidth == "s" ? 340 : cfg.PanelWidth == "l" ? 500 : 410;
            MaxHeight = Math.Max(200, barTop - 20);
            Left = Math.Max(8, Math.Min(x, SystemParameters.PrimaryScreenWidth - Width - 8));
            Top = barTop - 400;
            SizeChanged += delegate { Top = barTop - ActualHeight - 8; };

            var list = new StackPanel { Margin = new Thickness(8, 8, 8, 8) };
            foreach (Item i in cfg.Items.Where(it => !it.HidePanel)) list.Children.Add(Row(i));

            var open = new Button { Content = "Home Assistant öffnen" };
            open.SetResourceReference(StyleProperty, "Quiet");
            open.Click += delegate { App.Me.OpenHa(); Finish(); };
            var set = new Button { Content = "Einstellungen" };
            set.SetResourceReference(StyleProperty, "Quiet");
            set.Click += delegate { Finish(); App.Me.OpenSettings(); };
            var foot = new DockPanel { Margin = new Thickness(8, 6, 8, 6), LastChildFill = false };
            DockPanel.SetDock(set, Dock.Right);
            foot.Children.Add(set);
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
            dock.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });

            var frame = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = dock };
            frame.SetResourceReference(Border.BackgroundProperty, "Bg");
            frame.SetResourceReference(Border.BorderBrushProperty, "Line");
            Content = frame;

            hoverDelay.Tick += delegate { hoverDelay.Stop(); ShowPreview(); };
            changed = delegate { Dispatcher.BeginInvoke(new Action(Update)); };
            App.Me.Client.Changed += changed;
            Closing += delegate { closing = true; };
            Closed += delegate { App.Me.Client.Changed -= changed; HidePreview(); };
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
            var c = App.Me.Client;
            ShowStatus(c.Status == Link.Online ? "" : c.Status == Link.Connecting ? "Verbinde …" : "Nicht verbunden. " + c.Error);
        }

        void ShowStatus(string s)
        {
            status.Text = s;
            status.Visibility = s == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        async void Call(string domain, string service, string entity, Dict data)
        {
            string err = null;
            try { await App.Me.Client.CallService(domain, service, entity, data); }
            catch (Exception e) { err = "Nicht ausgeführt: " + e.Message; }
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

        static EntityState State(Item i)
        {
            EntityState s;
            App.Me.Client.States.TryGetValue(i.Entity, out s);
            return s;
        }

        static bool Usable(EntityState s)
        {
            return App.Me.Client.Status == Link.Online && s != null && s.State != "unavailable";
        }

        // ---------- Zeilen ----------

        UIElement Row(Item i)
        {
            string domain = i.Entity.Split('.')[0];
            bool attr = !string.IsNullOrEmpty(i.Attribute);  // Attribute (z. B. Helligkeit) werden angezeigt, nicht geschaltet
            FrameworkElement ctl, middle = null;
            bool cam = domain == "camera" || domain == "image", big = false;
            LightColor color = null;
            if (domain == "climate") ctl = Climate(i, out middle);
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
            row.Children.Add(n);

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
                sw.ToolTip = s == null || s.State == "unavailable" ? "Nicht verfügbar" : null;
                // Meldungen anderer Entitaeten sollen einen gerade geklickten Schalter nicht zurueckspringen lassen
                if (!reset && s != null && s == shown) return;
                shown = s;
                updating = true;
                sw.IsChecked = s != null && s.State == "on";
                updating = false;
            });
            return sw;
        }

        FrameworkElement Dimmer(Item i)
        {
            var sl = new Slider { Width = ChartW, Minimum = 0, Maximum = 100, LargeChange = 10, SmallChange = 1, IsMoveToPointEnabled = true };
            AutomationProperties.SetName(sl, "Helligkeit " + (i.Name ?? i.Entity));
            bool updating = false, pending = false;
            DateTime hold = DateTime.MinValue;
            var send = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            Action flush = delegate
            {
                send.Stop();
                if (!pending) return;
                pending = false;
                int pct = (int)Math.Round(sl.Value);
                if (pct == 0) Call("light", "turn_off", i.Entity, null);
                else Call("light", "turn_on", i.Entity, new Dict { { "brightness_pct", pct } });
            };
            send.Tick += delegate { flush(); };
            // Waehrend des Ziehens und kurz danach (Lampe blendet noch) keine Rueckmeldungen uebernehmen
            var settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2000) };
            settle.Tick += delegate { settle.Stop(); if (!closing) Update(); };
            sl.ValueChanged += delegate
            {
                sl.ToolTip = Math.Round(sl.Value) + " %";
                if (updating) return;
                hold = DateTime.UtcNow.AddMilliseconds(1800);
                pending = true;
                send.Stop(); send.Start();
                settle.Stop(); settle.Start();
            };
            Closing += delegate { flush(); settle.Stop(); };  // die letzte Wahl geht nicht verloren
            updaters.Add(delegate
            {
                EntityState s = State(i);
                sl.Visibility = Format.Dimmable(s) ? Visibility.Visible : Visibility.Collapsed;
                sl.IsEnabled = Usable(s);
                if (!reset && (pending || DateTime.UtcNow < hold)) return;
                double? b = s == null ? null : s.N("brightness");
                updating = true;
                sl.Value = s == null || s.State != "on" || b == null ? 0 : Math.Max(1, Math.Round(b.Value / 2.55));
                updating = false;
            });
            return sl;
        }

        FrameworkElement Climate(Item i, out FrameworkElement middle)
        {
            string name = i.Name ?? i.Entity;
            TextBlock now = App.Text("", 13, "Dim");
            now.ToolTip = "Gemessene Temperatur";
            middle = now;
            TextBlock target = App.Text("", 14, "Fg");
            target.FontWeight = FontWeights.SemiBold;
            target.TextAlignment = TextAlignment.Center;
            target.MinWidth = 50;
            target.ToolTip = "Solltemperatur";
            var minus = new Button { Content = "−", Width = 30, Padding = new Thickness(0, 3, 0, 3) };
            var plus = new Button { Content = "+", Width = 30, Padding = new Thickness(0, 3, 0, 3) };
            AutomationProperties.SetName(minus, name + " kälter");
            AutomationProperties.SetName(plus, name + " wärmer");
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
                target.Text = s != null && s.State == "off" ? "Aus" : (wanted ?? t) == null ? "–" : Temp((wanted ?? t).Value);
                target.Opacity = wanted == null ? 1 : 0.6;
            });
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(minus);
            p.Children.Add(target);
            p.Children.Add(plus);
            return p;
        }

        static string Temp(double v) { return v.ToString("0.0", CultureInfo.GetCultureInfo("de-DE")).Replace('-', '−') + "°"; }

        FrameworkElement Run(Item i, string domain)
        {
            var b = new Button { Content = "Ausführen", Padding = new Thickness(10, 3, 10, 3) };
            AutomationProperties.SetName(b, (i.Name ?? i.Entity) + " ausführen");
            b.Click += delegate { Call(domain, domain.EndsWith("button", StringComparison.Ordinal) ? "press" : "turn_on", i.Entity, null); };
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

        static string ChartColor(Item i)
        {
            return new[] { i.ChartColor, i.Color, App.Me.Cfg.ChartColor }.FirstOrDefault(ColorChoice.Valid) ?? "Accent";
        }

        FrameworkElement Chart(Item i)
        {
            var line = new Polyline { StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round };
            ColorChoice.Apply(line, Shape.StrokeProperty, ChartColor(i));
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
                if (s != null && !big) box.ToolTip = "Letzte " + History.Label(App.Me.Cfg.ChartHours) + ": " +
                    Format.Value(i, s.With(curve.Min)) + " bis " + Format.Value(i, s.With(curve.Max));
            });
            return box;
        }

        async void LoadCharts()
        {
            if (charts.Count == 0) return;
            try
            {
                var loaded = await History.Load(App.Me.Client, charts.Keys.ToList(), App.Me.Cfg.ChartHours);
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
            var b = new Button { Content = App.Text("Bild öffnen", 13, "Dim"), Margin = new Thickness(0, 0, -8, 0), Padding = new Thickness(8, 3, 8, 3) };
            b.SetResourceReference(StyleProperty, "Quiet");
            AutomationProperties.SetName(b, "Bild öffnen " + (i.Name ?? i.Entity));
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
            Rect area = SystemParameters.WorkArea;
            double rightRoom = area.Right - (Left + ActualWidth) - 16, leftRoom = Left - area.Left - 16;
            bool right = rightRoom >= wish || rightRoom >= leftRoom;
            double width = Math.Max(240, Math.Min(wish, Math.Max(rightRoom, leftRoom)));
            Action<Window> place = w =>
            {
                w.Left = right ? Left + ActualWidth + 8 : Left - w.ActualWidth - 8;
                w.Top = Math.Max(area.Top + 8, Top + ActualHeight - w.ActualHeight);
            };
            if (preview != null) preview.Close();
            if (chart)
            {
                var big = new ChartWindow(hoverItem, curve, ChartColor(hoverItem), width, place);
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
