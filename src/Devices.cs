using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace HaTaskbar
{
    using Dict = Dictionary<string, object>;

    // Bedienelemente fuer Rolllaeden, Medien, Schloesser, Saugroboter, Ventilatoren, Auswahllisten und Zahlenfelder
    public partial class Flyout
    {
        static bool Can(EntityState s, int feature) { return s != null && s.Can(feature); }

        static void ShowIf(UIElement e, bool on) { e.Visibility = on ? Visibility.Visible : Visibility.Collapsed; }

        static StackPanel Side(params UIElement[] parts)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (UIElement e in parts) p.Children.Add(e);
            return p;
        }

        static Button IconButton(string glyph, string label, Item i, Action click)
        {
            var b = new Button { Content = App.IconText(glyph, 12, "Fg"), Width = 30, Height = 26, Padding = new Thickness(0), Margin = new Thickness(4, 0, 0, 0) };
            Label(b, label, i);
            b.Click += delegate { click(); };
            return b;
        }

        static void Label(Button b, string label, Item i)
        {
            b.ToolTip = label;
            AutomationProperties.SetName(b, label + " " + (i.Name ?? i.Entity));
        }

        static void Glyph(Button b, string glyph) { ((TextBlock)b.Content).Text = glyph; }

        // Zustand als Wort neben den Knoepfen
        TextBlock StateText(Item i)
        {
            TextBlock t = App.Text("", 13, "Dim");
            t.MaxWidth = 130;
            updaters.Add(delegate
            {
                EntityState s = State(i);
                t.Text = Format.Value(i, s);
                ColorChoice.Apply(t, TextBlock.ForegroundProperty, Format.Level(i, s) > 0 ? Format.Brush(i, s) : "Dim");
            });
            return t;
        }

        // Regler, der erst sendet, wenn die Maus kurz stillsteht.
        // read: null = gerade kein Wert. range: passt die Grenzen an, darf fehlen.
        Slider Knob(Item i, string label, Func<EntityState, bool> shown, Func<EntityState, double?> read, Action<double> call, Action<Slider, EntityState> range = null)
        {
            var sl = new Slider { Width = ChartW, Minimum = 0, Maximum = 100, LargeChange = 10, SmallChange = 1, IsMoveToPointEnabled = true };
            AutomationProperties.SetName(sl, label + " " + (i.Name ?? i.Entity));
            bool updating = false, pending = false;
            DateTime hold = DateTime.MinValue;
            var send = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            Action flush = delegate
            {
                send.Stop();
                if (!pending) return;
                pending = false;
                call(sl.Value);
            };
            send.Tick += delegate { flush(); };
            // Waehrend des Ziehens und kurz danach (Lampe blendet noch) keine Rueckmeldungen uebernehmen
            var settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2000) };
            settle.Tick += delegate { settle.Stop(); if (!closing) Update(); };
            sl.ValueChanged += delegate
            {
                if (range == null) sl.ToolTip = label + ": " + Math.Round(sl.Value) + " %";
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
                ShowIf(sl, shown(s));
                sl.IsEnabled = Usable(s);
                if (!reset && (pending || DateTime.UtcNow < hold)) return;
                updating = true;
                if (range != null && s != null) range(sl, s);
                sl.Value = (s == null ? null : read(s)) ?? sl.Minimum;
                updating = false;
            });
            return sl;
        }

        FrameworkElement Dimmer(Item i)
        {
            return Knob(i, L.T("Helligkeit"), Format.Dimmable, s =>
            {
                double? b = s.N("brightness");
                return s.State != "on" || b == null ? (double?)null : Math.Max(1, Math.Round(b.Value / 2.55));
            }, v =>
            {
                int pct = (int)Math.Round(v);
                if (pct == 0) Call("light", "turn_off", i.Entity, null);
                else Call("light", "turn_on", i.Entity, new Dict { { "brightness_pct", pct } });
            });
        }

        // ---------- Betriebsart und Ventilator ----------

        // Uebliche Betriebsarten und Stufen. Andere stehen da, wie sie das Geraet nennt.
        static readonly Dictionary<string, string> Modes = new Dictionary<string, string> {
            { "off", "Aus" }, { "heat", "Heizen" }, { "cool", "Kühlen" }, { "heat_cool", "Heizen und Kühlen" }, { "auto", "Automatik" }, { "dry", "Entfeuchten" }, { "fan_only", "Lüften" },
            { "low", "Niedrig" }, { "medium", "Mittel" }, { "high", "Hoch" }, { "sleep", "Schlafen" }, { "eco", "Eco" }, { "none", "Keine" } };

        static string ModeName(string raw)
        {
            string de;
            if (raw == null) return "";
            if (Modes.TryGetValue(raw.ToLowerInvariant(), out de)) return L.T(de);
            return raw.Length == 0 ? raw : char.ToUpper(raw[0]) + raw.Substring(1).Replace('_', ' ');
        }

        // Kleine Zeile unter dem Namen. Ein Klick zeigt die Auswahl.
        FrameworkElement ModeLine(Item i, string label, string list, Func<EntityState, string> current, Action<string> set)
        {
            TextBlock text = App.Text("", 12, "Dim");
            TextBlock arrow = App.IconText("\uE70D", 8, "Dim");
            arrow.Margin = new Thickness(5, 1, 0, 0);
            var b = new Button { Content = Side(text, arrow), Padding = new Thickness(4, 0, 4, 1), HorizontalAlignment = HorizontalAlignment.Left, ToolTip = label };
            b.SetResourceReference(StyleProperty, "Quiet");
            b.Click += delegate
            {
                EntityState s = State(i);
                var m = new ContextMenu { PlacementTarget = b, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
                foreach (string o in Format.Texts(s, list))
                {
                    string mode = o;
                    var x = new MenuItem { Header = ModeName(mode).Replace("_", "__"), IsChecked = mode == current(s) };  // "_" waere sonst eine Zugriffstaste
                    x.Click += delegate { set(mode); };
                    m.Items.Add(x);
                }
                m.IsOpen = true;
            };
            updaters.Add(delegate
            {
                EntityState s = State(i);
                ShowIf(b, Format.Texts(s, list).Length > 1);
                b.IsEnabled = Usable(s);
                text.Text = s == null ? "" : ModeName(current(s));
                if (text.Text == "") text.Text = label;
                AutomationProperties.SetName(b, label + " " + (i.Name ?? i.Entity) + ": " + text.Text);
            });
            return b;
        }

        static double StepOf(EntityState s)
        {
            double step = s == null ? 1 : s.N("percentage_step") ?? 1;
            return step > 0 && step <= 100 ? step : 1;
        }

        // Stufen in Prozent. Ein Geraet mit drei Stufen rastet dreimal ein.
        FrameworkElement FanSpeed(Item i)
        {
            return Knob(i, L.T("Stufe"), s => Can(s, 1), s => s.State != "on" ? (double?)null : s.N("percentage"), v =>
            {
                // Abrunden wie Home Assistant: 67 hiesse bei drei Stufen schon die dritte, die zweite ist 66
                double step = StepOf(State(i));
                int pct = (int)Math.Floor(Math.Round(v / step) * step + 1e-6);
                if (pct == 0) Call("fan", "turn_off", i.Entity, null);
                else Call("fan", "set_percentage", i.Entity, new Dict { { "percentage", pct } });
            }, (x, s) =>
            {
                x.TickFrequency = StepOf(s);
                x.IsSnapToTickEnabled = true;
                x.SmallChange = x.TickFrequency;
                x.LargeChange = Math.Max(10, x.TickFrequency);
                x.ToolTip = L.T("Stufe") + ": " + Math.Round(x.Value) + " %";
            });
        }

        // ---------- Rollladen, Jalousie, Tor ----------

        FrameworkElement Cover(Item i, out FrameworkElement middle)
        {
            const int Open = 1, Close = 2, Position = 4, Stop = 8;
            TextBlock word = StateText(i);
            middle = Side(word, Knob(i, L.T("Offen"), s => Can(s, Position), s => s.N("current_position"),
                v => Call("cover", "set_cover_position", i.Entity, new Dict { { "position", (int)Math.Round(v) } })));
            Button up = IconButton("", L.T("Öffnen"), i, delegate { Call("cover", "open_cover", i.Entity, null); });
            Button stop = IconButton("", L.T("Anhalten"), i, delegate { Call("cover", "stop_cover", i.Entity, null); });
            Button down = IconButton("", L.T("Schließen"), i, delegate { Call("cover", "close_cover", i.Entity, null); });
            updaters.Add(delegate
            {
                EntityState s = State(i);
                bool usable = Usable(s), guess = s != null && s.A("assumed_state") == "True";  // geraten: beide Richtungen anbieten
                double? p = s == null ? null : s.N("current_position");
                ShowIf(word, !Can(s, Position));
                ShowIf(up, Can(s, Open));
                ShowIf(stop, Can(s, Stop));
                ShowIf(down, Can(s, Close));
                stop.IsEnabled = usable;
                up.IsEnabled = usable && (guess || (s.State != "opening" && (p == null ? s.State != "open" : p < 100)));
                down.IsEnabled = usable && (guess || (s.State != "closing" && (p == null ? s.State != "closed" : p > 0)));
            });
            return Side(up, stop, down);
        }

        // ---------- Musik und Fernseher ----------

        FrameworkElement Media(Item i, out FrameworkElement middle, out TextBlock title)
        {
            const int Pause = 1, Volume = 4, Next = 32, TurnOn = 128, TurnOff = 256, Stop = 4096, Play = 16384;
            Func<EntityState, bool> on = s => Usable(s) && s.State != "off" && s.State != "standby" && s.State != "unknown";
            middle = Knob(i, L.T("Lautstärke"), s => on(s) && Can(s, Volume), s => Math.Round((s.N("volume_level") ?? 0) * 100),
                v => Call("media_player", "volume_set", i.Entity, new Dict { { "volume_level", Math.Round(v) / 100 } }));
            // Gezielt an oder aus, wie bei den Schaltern
            Button power = IconButton("", L.T("Ein/Aus"), i, delegate { Call("media_player", on(State(i)) ? "turn_off" : "turn_on", i.Entity, null); });
            Button play = IconButton("", L.T("Abspielen"), i, delegate
            {
                EntityState s = State(i);
                bool runs = s != null && s.State == "playing";
                Call("media_player", !runs ? "media_play" : Can(s, Pause) ? "media_pause" : "media_stop", i.Entity, null);
            });
            Button next = IconButton("", L.T("Nächster Titel"), i, delegate { Call("media_player", "media_next_track", i.Entity, null); });
            TextBlock what = title = App.Text("", 12, "Dim");
            updaters.Add(delegate
            {
                EntityState s = State(i);
                bool active = on(s), runs = active && s.State == "playing";
                ShowIf(power, Can(s, active ? TurnOff : TurnOn));
                power.IsEnabled = Usable(s);
                ShowIf(play, active && Can(s, runs ? Pause | Stop : Play));
                Glyph(play, !runs ? "" : Can(s, Pause) ? "" : "");
                Label(play, !runs ? L.T("Abspielen") : Can(s, Pause) ? "Pause" : L.T("Anhalten"), i);
                ShowIf(next, active && Can(s, Next));
                what.Text = !active ? "" : string.Join(" – ", new[] { s.A("media_title"), s.A("media_artist") }.Where(x => !string.IsNullOrEmpty(x)));
                what.ToolTip = what.Text == "" ? null : what.Text;
                ShowIf(what, what.Text != "");
            });
            return Side(power, play, next);
        }

        // ---------- Schloss ----------

        // Aufschliessen braucht zwei Klicks mit etwas Abstand, damit kein Doppelklick die Tuer oeffnet
        FrameworkElement Lock(Item i, out FrameworkElement middle)
        {
            middle = StateText(i);
            var b = new Button { Padding = new Thickness(10, 3, 10, 3) };
            DateTime asked = DateTime.MinValue;
            var forget = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            Action show = delegate
            {
                EntityState s = State(i);
                bool locked = s != null && s.State == "locked";
                if (!locked) forget.Stop();
                string text = !locked ? L.T("Abschließen") : forget.IsEnabled ? L.T("Wirklich aufschließen?") : L.T("Aufschließen");
                b.Content = text;
                AutomationProperties.SetName(b, text + " " + (i.Name ?? i.Entity));
                ColorChoice.Apply(b, ForegroundProperty, forget.IsEnabled ? Format.LevelColor(null, 1) : "Fg");
                b.IsEnabled = Usable(s) && s.State != "locking" && s.State != "unlocking" && s.State != "unknown";
            };
            forget.Tick += delegate { forget.Stop(); show(); };
            b.Click += delegate
            {
                EntityState s = State(i);
                if (s == null) return;
                if (s.State != "locked") Call("lock", "lock", i.Entity, null);
                else if (!forget.IsEnabled)
                {
                    asked = DateTime.UtcNow;
                    forget.Start();
                }
                else if (DateTime.UtcNow - asked > TimeSpan.FromMilliseconds(600))
                {
                    forget.Stop();
                    Call("lock", "unlock", i.Entity, null);
                }
                show();
            };
            Closing += delegate { forget.Stop(); };
            updaters.Add(show);
            return b;
        }

        // ---------- Saugroboter ----------

        FrameworkElement Vacuum(Item i, out FrameworkElement middle)
        {
            const int Pause = 4, Stop = 8, Home = 16, Start = 8192;
            middle = StateText(i);
            Button run = IconButton("", L.T("Starten"), i, delegate
            {
                EntityState s = State(i);
                bool runs = s != null && s.State == "cleaning";
                Call("vacuum", !runs ? "start" : Can(s, Pause) ? "pause" : "stop", i.Entity, null);
            });
            Button home = IconButton("", L.T("Zur Ladestation"), i, delegate { Call("vacuum", "return_to_base", i.Entity, null); });
            updaters.Add(delegate
            {
                EntityState s = State(i);
                bool usable = Usable(s), runs = usable && s.State == "cleaning";
                ShowIf(run, Can(s, runs ? Pause | Stop : Start));
                Glyph(run, !runs ? "" : Can(s, Pause) ? "" : "");
                Label(run, !runs ? L.T("Starten") : Can(s, Pause) ? "Pause" : L.T("Anhalten"), i);
                ShowIf(home, Can(s, Home));
                run.IsEnabled = usable;
                home.IsEnabled = usable && s.State != "docked" && s.State != "returning";
            });
            return Side(run, home);
        }

        // ---------- Auswahlliste ----------

        FrameworkElement Select(Item i, string domain)
        {
            var c = new ComboBox { Width = 170, FontSize = 13 };
            AutomationProperties.SetName(c, i.Name ?? i.Entity);
            SettingsWindow.KeepWheel(c);
            bool updating = false;
            string[] options = new string[0];
            c.SelectionChanged += delegate
            {
                if (!updating && c.SelectedIndex >= 0) Call(domain, "select_option", i.Entity, new Dict { { "option", options[c.SelectedIndex] } });
            };
            EntityState shown = null;
            updaters.Add(delegate
            {
                EntityState s = State(i);
                c.IsEnabled = Usable(s);
                if (!reset && s != null && s == shown) return;  // wie beim Schalter: nicht zurueckspringen
                shown = s;
                updating = true;
                string[] now = Format.Texts(s, "options");
                if (!now.SequenceEqual(options))
                {
                    options = now;
                    c.Items.Clear();
                    foreach (string o in options) c.Items.Add(o);
                }
                c.SelectedIndex = s == null ? -1 : Array.IndexOf(options, s.State);
                updating = false;
            });
            return c;
        }

        // ---------- Zahlenfeld ----------

        // Wenige Schritte: Regler. Viele (z. B. 0 bis 10000): Feld zum Eintippen, ein Regler traefe den Wert nicht.
        FrameworkElement Number(Item i, string domain, out FrameworkElement middle)
        {
            Func<EntityState, double> step = s => { double v = s.N("step") ?? 1; return v > 0 ? v : 1; };
            Func<EntityState, bool> fine = s => s != null && ((s.N("max") ?? 100) - (s.N("min") ?? 0)) / step(s) > 200;
            Action<double> set = v => Call(domain, "set_value", i.Entity, new Dict { { "value", v } });

            var value = (TextBlock)Reading(i);
            Slider sl = Knob(i, L.T("Wert"), s => s != null && !fine(s), s => Format.Number(i, s), v => set(Snap(State(i), v)), (x, s) =>
            {
                x.Minimum = s.N("min") ?? 0;
                x.Maximum = Math.Max(x.Minimum, s.N("max") ?? 100);
                x.SmallChange = step(s);
                x.LargeChange = Math.Max(step(s), (x.Maximum - x.Minimum) / 10);
            });
            Action follow = delegate
            {
                EntityState s = State(i);
                double? n = s == null || fine(s) ? null : Format.Number(i, s);
                if (n != null && Math.Abs(n.Value - sl.Value) > 1e-9) value.Text = Format.Value(i, s.With(Snap(s, sl.Value)));
            };
            sl.ValueChanged += delegate { follow(); };

            var box = new TextBox { Width = 84, TextAlignment = TextAlignment.Right, FontSize = 13, Padding = new Thickness(6, 3, 6, 3) };
            AutomationProperties.SetName(box, i.Name ?? i.Entity);
            TextBlock unit = App.Text("", 13, "Dim");
            unit.Margin = new Thickness(6, 0, 0, 0);
            bool typed = false, updating = false;
            box.TextChanged += delegate { if (!updating) typed = true; };
            box.LostKeyboardFocus += delegate { typed = false; if (!closing) Update(); };
            box.KeyDown += delegate(object o, KeyEventArgs e)
            {
                EntityState s = State(i);
                if (e.Key != Key.Enter || s == null) return;
                e.Handled = true;
                double? v = Format.Parse(box.Text);
                double min = s.N("min") ?? 0, max = s.N("max") ?? 100;
                if (v == null || v < min || v > max)
                {
                    box.SetResourceReference(BorderBrushProperty, "Warn");
                    ShowStatus(L.T("Bitte eine Zahl von {0} bis {1} eingeben", min.ToString(L.Culture), max.ToString(L.Culture)));
                    return;
                }
                typed = false;
                set(v.Value);
            };
            EntityState shown = null;
            updaters.Add(delegate
            {
                EntityState s = State(i);
                bool text = fine(s);
                ShowIf(value, !text);
                ShowIf(box, text);
                ShowIf(unit, text);
                follow();  // bis Home Assistant bestaetigt, zaehlt der Regler
                if (!text) return;
                box.IsEnabled = Usable(s);
                box.ToolTip = L.T("Mit Enter übernehmen");
                unit.Text = string.IsNullOrEmpty(i.Unit) ? s.A("unit_of_measurement") ?? "" : i.Unit;
                ShowIf(unit, !i.HideUnit && unit.Text != "");
                if (typed || (!reset && s == shown)) return;
                shown = s;
                double? n = Format.Number(i, s);
                updating = true;
                box.Text = n == null ? "" : n.Value.ToString("0.######", L.Culture);
                updating = false;
                box.SetResourceReference(BorderBrushProperty, "Line");
            });
            middle = sl;
            return Side(value, box, unit);
        }

        // Auf die Schrittweite runden, die Home Assistant verlangt
        static double Snap(EntityState s, double v)
        {
            double min = s.N("min") ?? 0, step = s.N("step") ?? 1;
            if (step <= 0) step = 1;
            return Math.Round(min + Math.Round((v - min) / step) * step, 6);
        }
    }
}
