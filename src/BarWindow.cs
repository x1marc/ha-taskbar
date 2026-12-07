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
        public Hotkeys Keys;         // nur im Fenster des Hauptbildschirms
        public readonly IntPtr Own;  // Taskleiste eines weiteren Bildschirms, sonst leer
        public bool Off;             // der Benutzer will die Anzeige nur auf einem anderen Bildschirm
        IntPtr Bar { get { return Own != IntPtr.Zero ? Own : Taskbar.Handle(); } }
        readonly HashSet<Border> rotating = new HashSet<Border>();  // teilen sich einen Platz
        int turn;
        DateTime turned = DateTime.UtcNow;
        readonly Ask ask = new Ask();
        readonly DispatcherTimer lapse = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Ask.Seconds + 0.1) };
        DateTime tapped;

        public BarWindow(IntPtr own)
        {
            Own = own;
            Title = own == IntPtr.Zero ? "HA Taskbar" : "HA Taskbar 2";
            App.Float(this, false);
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));  // fast unsichtbar, aber anklickbar
            ShowActivated = false;
            Left = Top = -10000; Width = Height = 10;
            hover.Child = row;
            Content = hover;

            MouseEnter += delegate { hover.SetResourceReference(Border.BackgroundProperty, "Hover"); };
            MouseLeave += delegate { Backdrop(); };
            MouseLeftButtonUp += delegate { Click(); };
            MouseRightButtonUp += delegate { Menu(); };

            Action changed = delegate { Dispatcher.BeginInvoke(new Action(Refresh)); };
            App.Me.Hub.Changed += changed;
            hook = delegate { Follow(); };
            SourceInitialized += delegate
            {
                hwnd = new WindowInteropHelper(this).Handle;
                Native.NoActivate(this);
                if (own == IntPtr.Zero)
                {
                    Keys = new Hotkeys(hwnd, RunKey);
                    Keys.Apply(App.Me.Cfg.Hotkeys);
                }
                IntPtr events = Native.SetWinEventHook(3, 3, IntPtr.Zero, hook, 0, 0, 0);  // EVENT_SYSTEM_FOREGROUND
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                t.Tick += delegate { Tick(); };
                t.Start();
                // Beim Beenden abmelden: eine spaete Meldung traefe auf ein geschlossenes Fenster
                lapse.Tick += delegate { lapse.Stop(); Refresh(); };
                Closed += delegate
                {
                    gone = true;
                    t.Stop();
                    lapse.Stop();
                    Native.UnhookWinEvent(events);
                    App.Me.Hub.Changed -= changed;
                    if (flyout != null) flyout.Close();
                };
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
            Hub hub = App.Me.Hub;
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
                EntityState before = null;  // geklickt, Home Assistant hat die Aenderung noch nicht gemeldet
                bool tap = i.Tap && Deed.Possible(i.Entity);
                if (tap)
                {
                    cell.Background = Brushes.Transparent;
                    cell.MouseEnter += delegate { if (Now(i) != null) cell.SetResourceReference(Border.BackgroundProperty, "Hover"); };
                    cell.MouseLeave += delegate { cell.Background = Brushes.Transparent; };
                    cell.MouseLeftButtonUp += delegate(object o, System.Windows.Input.MouseButtonEventArgs e)
                    {
                        Deed d = Now(i);
                        if (d == null) return;  // gerade nichts zu schalten: wie sonst das Fenster oeffnen
                        e.Handled = true;
                        if (before != null) return;
                        if (d.Question != null ? !ask.Confirmed(i.Entity) : DateTime.UtcNow - tapped < TimeSpan.FromMilliseconds(600)) { lapse.Stop(); lapse.Start(); Refresh(); return; }
                        tapped = DateTime.UtcNow;
                        if (!Once(i)) before = hub.Get(i.Entity);
                        d.Run(i.Entity, name);
                        lapse.Stop(); lapse.Start();
                        Refresh();
                    };
                }
                row.Children.Add(cell);
                if (i.Rotate) rotating.Add(cell);
                updaters.Add(delegate
                {
                    EntityState s = hub.Get(i.Entity);
                    Link link = hub.Status(i.Entity);
                    cell.Opacity = link == Link.Online || link == Link.NoLogin ? 1 : 0.45;  // veraltete Werte blass
                    string brush = Format.Brush(i, s);
                    val.Text = Format.Value(i, s);
                    if (tap)
                    {
                        if (before != null && (s != before || DateTime.UtcNow - tapped > TimeSpan.FromSeconds(Ask.Seconds))) before = null;
                        inner.Opacity = before == null ? 1 : 0.5;
                        Deed d = Now(i);
                        cell.ToolTip = d == null ? (cfg.HideLabels ? name : null) : name + ": " + d.Text;
                        if (d != null && d.Question != null && ask.Open(i.Entity)) { val.Text = L.T("Wirklich?"); brush = Format.LevelColor(null, 1); }
                        else if (Once(i)) val.Text = s == null || s.State == "unavailable" ? "–" : "Start";
                    }
                    ColorChoice.Apply(val, TextBlock.ForegroundProperty, brush);
                    ColorChoice.Apply(icon, TextBlock.ForegroundProperty, brush);
                    cell.Tag = link != Link.NoLogin && (!i.OnlyWarn || Format.Level(i, s) > 0);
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
                hintText.Text = !hub.LoggedIn ? L.T("Anmelden …")
                    : cfg.Items.Count == 0 ? L.T("Werte wählen …")
                    : hub.Trouble() == null && row.Children.Count > 1 ? L.T("Alles in Ordnung") : L.T("Öffnen");
                hint.Tag = !row.Children.Cast<FrameworkElement>().Any(e => e != hint && (e.Tag as bool?) == true);
            });
            Backdrop();
            Refresh();
        }

        void Refresh()
        {
            if (gone) return;
            foreach (Action a in updaters) a();
            ToolTip = App.Me.Hub.Trouble();
            Place();
        }

        void Tick()
        {
            if (ticks++ % 10 == 0)  // alle 3 s
            {
                if (Own == IntPtr.Zero)
                {
                    App.Me.CheckTheme();
                    App.Me.SyncBars();
                }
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
            IntPtr bar = Bar;
            if (measuring || Off || bar == IntPtr.Zero) return;
            measuring = true;
            try
            {
                var g = await Task.Run(() => Taskbar.Gaps(bar));
                if (g.Count > 0) gaps = g;
                if (!gone) Place();
            }
            catch (Exception) { }  // Explorer startet gerade neu: naechster Durchlauf misst wieder
            finally { measuring = false; }
        }

        // Haelt uns ueber der Taskleiste und blendet bei Vollbild aus
        void Follow()
        {
            if (gone || Application.Current == null) return;
            IntPtr bar = Bar;
            RECT b;
            bool show = !Off && bar != IntPtr.Zero && Native.GetWindowRect(bar, out b) && (App.Me.Cfg.KeepFullscreen || !Taskbar.FullscreenActive(bar));
            Visibility v = show ? Visibility.Visible : Visibility.Hidden;
            if (Visibility != v) Visibility = v;
            if (!show) return;
            Native.GetWindowRect(bar, out b);
            if (b.T != last.T || b.B != last.B || b.L != last.L || b.R != last.R) Place();
            if (Taskbar.IsAbove(bar, hwnd))
                Native.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x13);  // TOPMOST, ohne Groesse/Position/Fokus
        }

        public void Place()
        {
            IntPtr bar = Bar;
            PresentationSource src = PresentationSource.FromVisual(this);
            RECT b;
            if (src == null || bar == IntPtr.Zero || gaps.Count == 0 || !Native.GetWindowRect(bar, out b)) return;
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

        static Deed Now(Item i) { return App.Me.Hub.Status(i.Entity) == Link.Online ? Deed.For(i.Entity, App.Me.Hub.Get(i.Entity)) : null; }

        // Szenen und Taster haben keinen Zustand, nur den Zeitpunkt des letzten Ausloesens
        static bool Once(Item i)
        {
            string d = i.Entity.Split('.')[0];
            return d == "scene" || d == "button" || d == "input_button" || d == "script";
        }

        void Click()
        {
            if (App.Me.Cfg.Click == "ha" && !Empty) App.Me.OpenHa();
            else Panel();
        }

        static bool Empty { get { return !App.Me.Hub.LoggedIn || App.Me.Cfg.Items.Count == 0; } }

        public bool PanelOpen { get { return flyout != null; } }
        public bool IsOn(IntPtr screen) { return Native.MonitorFromWindow(Bar, 2) == screen; }

        public void Panel()
        {
            if (Empty) { App.Me.OpenSettings(); return; }
            if (flyout != null) { flyout.Close(); return; }
            RECT w = Taskbar.Screen(Bar).Work;
            double scale = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
            flyout = new Flyout(Left, Top, new Rect(w.L / scale, w.T / scale, (w.R - w.L) / scale, (w.B - w.T) / scale));
            flyout.Closed += delegate { flyout = null; };
            flyout.Show();
            flyout.Activate();
        }

        public void News()
        {
            if (flyout == null) Panel();
            if (flyout != null) flyout.ShowNews(true);
        }

        async void RunKey(Hotkey k)
        {
            if (k.Action == "ha") { App.Me.OpenHa(); return; }
            if (k.Action == "search") { App.Me.OpenSearch(); return; }
            if (k.Action != "entity") { App.Me.TogglePanel(); return; }
            string d = k.Entity.Split('.')[0], err = null;
            try { await App.Me.Hub.CallService(d, HaClient.Trigger(d), k.Entity, null); }
            catch (Exception e) { err = e.Message; }
            if (err != null) App.Me.Notifier.Show(k.Name ?? k.Entity, L.T("Nicht ausgeführt: ") + err);
        }

        void Menu()
        {
            if (flyout != null) flyout.Close();
            var m = new ContextMenu();
            if (App.Me.Cfg.Click == "ha" && App.Me.Cfg.Items.Count > 0) Add(m, L.T("Werte anzeigen"), false, Panel);
            if (!Empty) Add(m, L.T("Schnellsuche …"), false, App.Me.OpenSearch);
            if (!Empty) Add(m, L.T("Nachrichten …"), false, News);
            foreach (var door in App.Me.Doors()) Add(m, door.Key, false, door.Value);
            Quiet quiet = App.Me.Quiet;
            if (quiet.Manual) Add(m, quiet.Text, true, delegate { quiet.Set(null); });
            else Add(m, L.T("1 Stunde nicht stören"), false, delegate { quiet.Set(TimeSpan.FromHours(1)); });
            Add(m, L.T("Einstellungen …"), false, App.Me.OpenSettings);
            m.Items.Add(new Separator());
            Add(m, L.T("Rechts anzeigen"), App.Me.Cfg.Side == "right", delegate
            {
                App.Me.Cfg.Side = App.Me.Cfg.Side == "right" ? "left" : "right";
                App.Me.Cfg.Save();
                foreach (BarWindow b in App.Me.Bars) b.Place();
            });
            Add(m, L.T("Mit Windows starten"), App.Autostart, delegate { App.Autostart = !App.Autostart; });
            m.Items.Add(new Separator());
            Add(m, L.T("Beenden"), false, App.Me.Shutdown);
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
