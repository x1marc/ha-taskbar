using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace HaTaskbar
{
    // Durchsichtiges Fenster, das genau ueber einer freien Stelle der Taskleiste liegt.
    public class BarWindow : Window
    {
        readonly StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        readonly Border hover = new Border { CornerRadius = new CornerRadius(4), Margin = new Thickness(2, 4, 2, 4), Padding = new Thickness(4, 0, 4, 0) };
        readonly List<Action> updaters = new List<Action>();
        readonly Native.WinEventProc hook;  // Referenz halten, sonst raeumt der GC den Callback ab
        List<KeyValuePair<int, int>> gaps = new List<KeyValuePair<int, int>>();
        IntPtr hwnd;
        bool measuring;
        int ticks;
        RECT last;
        Flyout flyout;
        bool gone;
        public Hotkeys Keys;
        readonly HashSet<Border> rotating = new HashSet<Border>();  // teilen sich einen Platz
        int turn;
        DateTime turned = DateTime.UtcNow;

        public BarWindow()
        {
            Title = "HA Taskleiste";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));  // fast unsichtbar, aber anklickbar
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            FontFamily = App.Ui;
            UseLayoutRounding = true;
            Left = Top = -10000; Width = Height = 10;
            hover.Child = row;
            Content = hover;

            MouseEnter += delegate { hover.SetResourceReference(Border.BackgroundProperty, "Hover"); };
            MouseLeave += delegate { Backdrop(); };
            MouseLeftButtonUp += delegate { Click(); };
            MouseRightButtonUp += delegate { Menu(); };

            App.Me.Client.Changed += delegate { Dispatcher.BeginInvoke(new Action(Refresh)); };
            hook = delegate { Follow(); };
            SourceInitialized += delegate
            {
                hwnd = new WindowInteropHelper(this).Handle;
                Native.NoActivate(this);
                Keys = new Hotkeys(hwnd, RunKey);
                Keys.Apply(App.Me.Cfg.Hotkeys);
                IntPtr events = Native.SetWinEventHook(3, 3, IntPtr.Zero, hook, 0, 0, 0);  // EVENT_SYSTEM_FOREGROUND
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                t.Tick += delegate { Tick(); };
                t.Start();
                // Beim Beenden abmelden: eine spaete Meldung traefe auf ein geschlossenes Fenster
                Closed += delegate { gone = true; t.Stop(); Native.UnhookWinEvent(events); };
                Rebuild();
            };
        }

        void Backdrop()
        {
            if (App.Me.Cfg.Backdrop || IsMouseOver) hover.SetResourceReference(Border.BackgroundProperty, "Hover");
            else hover.Background = null;
        }

        public void Rebuild()
        {
            row.Children.Clear();
            updaters.Clear();
            rotating.Clear();
            if (flyout != null) flyout.Close();
            var client = App.Me.Client;
            Config cfg = App.Me.Cfg;
            double font = cfg.Size == "s" ? 11.5 : cfg.Size == "l" ? 15 : 13;
            double gap = cfg.Spacing == "s" ? 4 : cfg.Spacing == "l" ? 12 : 7;
            // Wechselnde Werte stehen alle an der Stelle des ersten von ihnen
            List<Item> shown = cfg.Items.Where(i => i.Bar).ToList();
            List<Item> turns = shown.Where(i => i.Rotate).ToList();
            if (turns.Count > 1)
            {
                int at = shown.IndexOf(turns[0]);
                shown.RemoveAll(i => i.Rotate);
                shown.InsertRange(at, turns);
            }
            foreach (Item it in shown)
            {
                Item i = it;
                string name = i.Name ?? i.Entity;
                TextBlock val = App.Text("–", font, "Fg");
                val.FontWeight = FontWeights.SemiBold;
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                if (!cfg.HideLabels)
                {
                    text.MinWidth = 40;
                    if (name != "") text.Children.Add(App.Text(name, font - 2, "Dim"));
                }
                text.Children.Add(val);
                TextBlock icon = App.IconText(Format.Glyph(i), font + 4, "Fg");
                icon.Margin = new Thickness(0, 0, 6, 0);
                var inner = new StackPanel { Orientation = Orientation.Horizontal };
                inner.Children.Add(icon);
                inner.Children.Add(text);
                var cell = new Border { Child = inner, Padding = new Thickness(gap, 0, gap, 0), BorderThickness = new Thickness(cfg.Separators ? 1 : 0, 0, 0, 0) };
                if (cfg.HideLabels) cell.ToolTip = name;
                row.Children.Add(cell);
                if (i.Rotate) rotating.Add(cell);
                updaters.Add(delegate
                {
                    EntityState s;
                    client.States.TryGetValue(i.Entity, out s);
                    string brush = Format.Brush(i, s);
                    val.Text = Format.Value(i, s);
                    ColorChoice.Apply(val, TextBlock.ForegroundProperty, brush);
                    ColorChoice.Apply(icon, TextBlock.ForegroundProperty, brush);
                    cell.Tag = client.Status != Link.NoLogin && (!i.OnlyWarn || Format.Level(i, s) > 0);
                });
            }
            var hintText = App.Text("", 12, "Fg");
            var hintStack = new StackPanel();
            hintStack.Children.Add(App.Text("Home Assistant", 11, "Dim"));
            hintStack.Children.Add(hintText);
            var hint = new Border { Child = hintStack, Padding = new Thickness(7, 0, 7, 0) };
            row.Children.Add(hint);
            // Tag = soll angezeigt werden (Place entscheidet danach noch ueber den Platz).
            // Der Hinweis springt ein, wenn sonst nichts zu sehen und damit nichts anklickbar waere.
            updaters.Add(delegate
            {
                hintText.Text = client.Status == Link.NoLogin ? "Anmelden …"
                    : cfg.Items.Count == 0 ? "Werte wählen …"
                    : client.Status == Link.Online && row.Children.Count > 1 ? "Alles in Ordnung" : "Öffnen";
                hint.Tag = !row.Children.Cast<FrameworkElement>().Any(e => e != hint && (e.Tag as bool?) == true);
            });
            Backdrop();
            Refresh();
        }

        void Refresh()
        {
            foreach (Action a in updaters) a();
            var c = App.Me.Client;
            row.Opacity = c.Status == Link.Online || c.Status == Link.NoLogin ? 1 : 0.45;  // veraltete Werte blass
            ToolTip = c.Status == Link.Online ? null
                : c.Status == Link.Connecting ? "Verbinde mit Home Assistant …"
                : c.Status == Link.Offline ? "Home Assistant nicht erreichbar: " + c.Error : c.Error;
            Place();
        }

        void Tick()
        {
            if (ticks++ % 10 == 0)  // alle 3 s
            {
                App.Me.CheckTheme();
                Measure();
            }
            // Beim Zeigen mit der Maus anhalten, damit man in Ruhe lesen kann
            if (IsMouseOver) turned = DateTime.UtcNow;
            else if (rotating.Count > 1 && (DateTime.UtcNow - turned).TotalSeconds >= App.Me.Cfg.RotateSeconds)
            {
                turned = DateTime.UtcNow;
                turn++;
                Place();
            }
            Follow();
        }

        async void Measure()
        {
            IntPtr bar = Taskbar.Handle();
            if (measuring || bar == IntPtr.Zero) return;
            measuring = true;
            try
            {
                var g = await Task.Run(() => Taskbar.Gaps(bar));
                if (g.Count > 0) gaps = g;
                Place();
            }
            catch (Exception) { }  // Explorer startet gerade neu: naechster Durchlauf misst wieder
            finally { measuring = false; }
        }

        // Haelt uns ueber der Taskleiste und blendet bei Vollbild aus
        void Follow()
        {
            if (gone || Application.Current == null) return;
            IntPtr bar = Taskbar.Handle();
            bool show = bar != IntPtr.Zero && (App.Me.Cfg.KeepFullscreen || !Taskbar.FullscreenActive(bar));
            Visibility v = show ? Visibility.Visible : Visibility.Hidden;
            if (Visibility != v) Visibility = v;
            if (!show) return;
            RECT b;
            Native.GetWindowRect(bar, out b);
            if (b.T != last.T || b.B != last.B || b.L != last.L || b.R != last.R) Place();
            if (Taskbar.IsAbove(bar, hwnd))
                Native.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x13);  // TOPMOST, ohne Groesse/Position/Fokus
        }

        void Place()
        {
            IntPtr bar = Taskbar.Handle();
            PresentationSource src = PresentationSource.FromVisual(this);
            if (src == null || bar == IntPtr.Zero || gaps.Count == 0) return;
            RECT b;
            Native.GetWindowRect(bar, out b);
            last = b;
            double scale = src.CompositionTarget.TransformToDevice.M11;
            bool right = App.Me.Cfg.Side == "right";
            var gap = right ? gaps[gaps.Count - 1] : gaps[0];
            double room = (gap.Value - gap.Key) / scale - 8;

            // Was nicht in die Luecke passt, faellt von hinten weg (bleibt im Aufklappfenster sichtbar)
            double w = 12;
            bool full = false;
            bool leading = true;
            double slot = 0;
            foreach (Border e in row.Children)
            {
                e.MinWidth = 0;
                e.Visibility = Visibility.Visible;
                e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                if (rotating.Contains(e) && (e.Tag as bool?) == true) slot = Math.Max(slot, e.DesiredSize.Width);
            }
            List<Border> wheel = row.Children.Cast<Border>().Where(e => rotating.Contains(e) && (e.Tag as bool?) == true).ToList();
            Border current = wheel.Count == 0 ? null : wheel[turn % wheel.Count];
            if (current != null) { current.MinWidth = slot; current.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); }
            foreach (Border e in row.Children)
            {
                bool fits = (e.Tag as bool?) == true && !full && (e == current || !rotating.Contains(e));
                if (fits && w + e.DesiredSize.Width > room) { full = true; fits = false; }
                if (fits)
                {
                    w += e.DesiredSize.Width;
                    if (leading) e.BorderBrush = null;  // keine Trennlinie vor dem ersten Wert
                    else e.SetResourceReference(Border.BorderBrushProperty, "Sep");
                    leading = false;
                }
                else e.Visibility = Visibility.Collapsed;
            }
            w = Math.Ceiling(w) + 1;
            Width = w;
            Height = (b.B - b.T) / scale;
            Top = b.T / scale;
            Left = right ? gap.Value / scale - w - 4 : gap.Key / scale + 4;
        }

        void Click()
        {
            if (App.Me.Client.Status == Link.NoLogin || App.Me.Cfg.Items.Count == 0) { App.Me.OpenSettings(); return; }
            if (App.Me.Cfg.Click == "ha") App.Me.OpenHa();
            else Panel();
        }

        void Panel()
        {
            if (flyout != null) { flyout.Close(); return; }
            flyout = new Flyout(Left, Top);
            flyout.Closed += delegate { flyout = null; };
            flyout.Show();
            flyout.Activate();
        }

        async void RunKey(Hotkey k)
        {
            if (k.Action == "ha") { App.Me.OpenHa(); return; }
            if (k.Action != "entity")
            {
                if (App.Me.Client.Status == Link.NoLogin || App.Me.Cfg.Items.Count == 0) App.Me.OpenSettings();
                else Panel();
                return;
            }
            string d = k.Entity.Split('.')[0], err = null;
            try
            {
                if (d == "scene" || d == "script") await App.Me.Client.CallService(d, "turn_on", k.Entity, null);
                else if (d == "button" || d == "input_button") await App.Me.Client.CallService(d, "press", k.Entity, null);
                else await App.Me.Client.CallService(d, "toggle", k.Entity, null);
            }
            catch (Exception e) { err = e.Message; }
            if (err != null) App.Me.Notifier.Show(k.Name ?? k.Entity, "Nicht ausgeführt: " + err);
        }

        void Menu()
        {
            if (flyout != null) flyout.Close();
            var m = new ContextMenu();
            if (App.Me.Cfg.Click == "ha" && App.Me.Cfg.Items.Count > 0) Add(m, "Werte anzeigen", false, Panel);
            Add(m, "Home Assistant öffnen", false, App.Me.OpenHa);
            Add(m, "Einstellungen …", false, App.Me.OpenSettings);
            m.Items.Add(new Separator());
            Add(m, "Rechts anzeigen", App.Me.Cfg.Side == "right", delegate
            {
                App.Me.Cfg.Side = App.Me.Cfg.Side == "right" ? "left" : "right";
                App.Me.Cfg.Save();
                Place();
            });
            Add(m, "Mit Windows starten", App.Autostart, delegate { App.Autostart = !App.Autostart; });
            m.Items.Add(new Separator());
            Add(m, "Beenden", false, App.Me.Shutdown);
            Native.SetForegroundWindow(hwnd);  // sonst schliesst das Menue nicht beim Klick daneben
            m.PlacementTarget = this;
            m.Placement = PlacementMode.Top;
            m.IsOpen = true;
        }

        static void Add(ContextMenu m, string text, bool check, Action a)
        {
            var i = new MenuItem { Header = text, IsChecked = check };
            i.Click += delegate { a(); };
            m.Items.Add(i);
        }
    }
}
