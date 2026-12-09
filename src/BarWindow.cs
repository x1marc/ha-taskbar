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
        readonly StackPanel row = new StackPanel();
        readonly Border hover = new Border { CornerRadius = new CornerRadius(4) };
        bool upright;                // Taskleiste am linken oder rechten Rand: Werte untereinander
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
        readonly DispatcherTimer hold = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        bool moving;                 // laenger gedrueckt gehalten: die Anzeige haengt an der Maus
        int grabbed, startedAt;      // Pixel entlang der Leiste: Maus und Anfang der Anzeige beim Anfassen
        double x = -10000, y = -10000;  // Lage auf dem Bildschirm (DIP)
        bool inside;                 // Unterfenster der Taskleiste (sonst bei Vollbild ein eigenes Fenster)
        Action finish;               // abmelden und anhalten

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
            PreviewMouseLeftButtonDown += delegate { hold.Stop(); hold.Start(); };
            PreviewMouseLeftButtonUp += delegate { hold.Stop(); };
            MouseLeave += delegate { hold.Stop(); };
            MouseMove += delegate { if (moving) Drag(); };
            LostMouseCapture += delegate { Settle(); };
            hold.Tick += delegate { hold.Stop(); Grab(); };
            MouseLeftButtonUp += delegate { if (moving) ReleaseMouseCapture(); else Click(); };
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
                finish = delegate
                {
                    if (gone) return;
                    gone = true;
                    t.Stop();
                    lapse.Stop();
                    hold.Stop();
                    Native.UnhookWinEvent(events);
                    App.Me.Hub.Changed -= changed;
                    if (flyout != null) flyout.Close();
                };
                bool leaving = false;
                Closing += delegate { leaving = true; };
                Closed += delegate { finish(); };
                ((HwndSource)PresentationSource.FromVisual(this)).AddHook(
                    delegate(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
                    {
                        if (msg == 0x21 && inside)  // WM_MOUSEACTIVATE: die Taskleiste nicht aktivieren
                        {
                            handled = true;
                            return new IntPtr(3);  // MA_NOACTIVATE
                        }
                        if (msg == 0x02 && !leaving) Lose();  // WM_DESTROY ohne Close()
                        return IntPtr.Zero;
                    });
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
            RECT bar;
            upright = Native.GetWindowRect(Bar, out bar) && bar.Upright;
            row.Orientation = upright ? Orientation.Vertical : Orientation.Horizontal;
            row.VerticalAlignment = upright ? VerticalAlignment.Top : VerticalAlignment.Center;
            hover.Margin = upright ? new Thickness(3, 2, 3, 2) : new Thickness(2, 4, 2, 4);
            hover.Padding = upright ? new Thickness(0, 4, 0, 4) : new Thickness(4, 0, 4, 0);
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
                    if (!upright) text.MinWidth = 40;
                    if (name != "") text.Children.Add(Narrow(App.Text(name, font - 2, "Dim"), false));
                }
                text.Children.Add(Narrow(val, true));
                TextBlock icon = App.IconText(Format.Glyph(i), font + 4, "Fg");
                if (upright) icon.HorizontalAlignment = HorizontalAlignment.Center;
                else icon.Margin = new Thickness(0, 0, 6, 0);
                var inner = new StackPanel { Orientation = upright ? Orientation.Vertical : Orientation.Horizontal };
                if (!upright || cfg.HideLabels || name == "") inner.Children.Add(icon);  // senkrecht ist wenig Platz: Name oder Symbol
                inner.Children.Add(text);
                int line = cfg.Separators ? 1 : 0;
                var cell = new Border { Child = inner, Padding = upright ? new Thickness(0, gap / 2, 0, gap / 2) : new Thickness(gap, 0, gap, 0), BorderThickness = upright ? new Thickness(0, line, 0, 0) : new Thickness(line, 0, 0, 0) };
                string tip = cfg.HideLabels || upright ? name : null;  // senkrecht ist der Name oft gekuerzt
                cell.ToolTip = tip;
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
                        cell.ToolTip = d == null ? tip : name + ": " + d.Text;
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
            hintStack.Children.Add(Narrow(App.Text(upright ? "HA" : "Home Assistant", 11, "Dim"), false));
            hintStack.Children.Add(Narrow(hintText, true));
            var hint = new Border { Child = hintStack, Padding = upright ? new Thickness(0, 7, 0, 7) : new Thickness(7, 0, 7, 0) };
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

        // Senkrecht ist die Leiste schmal: Text wird kleiner, bis er passt. Lange Namen werden vorher gekuerzt, sonst waeren sie unlesbar.
        FrameworkElement Narrow(TextBlock t, bool whole)
        {
            if (!upright) return t;
            if (!whole) t.MaxWidth = 54;
            return new Viewbox { Child = t, StretchDirection = StretchDirection.DownOnly };
        }

        void Refresh()
        {
            if (gone) return;
            foreach (Action a in updaters) a();
            ToolTip = App.Me.Hub.Trouble();
            Place();
        }

        // Explorer hat die Taskleiste samt Anzeige abgeraeumt. Endet Explorer hart, kommt dazu keine Nachricht: daher auch Tick().
        void Lose()
        {
            if (gone) return;
            finish();
            App.Me.BarLost(this);
        }

        void Tick()
        {
            if (!Native.IsWindow(hwnd)) { Lose(); return; }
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
            RECT b, now;
            if (!Native.GetWindowRect(bar, out b)) return;
            measuring = true;
            try
            {
                var g = await Task.Run(() => Taskbar.Gaps(bar, b));
                if (gone) return;
                // Waehrend des Messens an einen anderen Rand gewandert: diese Luecken gelten nicht mehr
                if (g.Count > 0 && Native.GetWindowRect(bar, out now) && now.Upright == b.Upright && upright == b.Upright) gaps = g;
                Place();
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
            bool full = bar != IntPtr.Zero && Taskbar.FullscreenActive(bar);
            bool show = !Off && bar != IntPtr.Zero && Native.GetWindowRect(bar, out b) && (App.Me.Cfg.KeepFullscreen || !full);
            Visibility v = show ? Visibility.Visible : Visibility.Hidden;
            if (Visibility != v) Visibility = v;
            if (!show) return;
            Embed(!full);  // bei Vollbild liegt die Taskleiste dahinter, die Anzeige soll aber sichtbar bleiben
            Native.GetWindowRect(bar, out b);
            if (b.Upright != upright)
            {
                gaps.Clear();
                Put(-10000, -10000);  // bis die neue Leiste vermessen ist
                Rebuild();
                ticks = 0;
                return;
            }
            if (b.T != last.T || b.B != last.B || b.L != last.L || b.R != last.R) Place();
            if (inside ? Native.GetWindow(hwnd, 3) != IntPtr.Zero : Taskbar.IsAbove(bar, hwnd))
                Native.SetWindowPos(hwnd, new IntPtr(inside ? 0 : -1), 0, 0, 0, 0, 0x13);  // TOP bzw. TOPMOST, ohne Groesse/Position/Fokus
        }

        // Start und Suche heben die Taskleiste ueber alle Fenster, die immer oben liegen. Als ihr Unterfenster bleibt die Anzeige sichtbar.
        // Einhaengen geht nur, solange beide zu sind; sonst beim naechsten Durchlauf.
        void Embed(bool want)
        {
            IntPtr bar = Bar;
            if (hwnd == IntPtr.Zero || bar == IntPtr.Zero) return;
            if (want && inside && Native.GetParent(hwnd) != bar)  // neue Taskleiste, die alte blieb stehen
            {
                if (Native.SetParent(hwnd, bar) != IntPtr.Zero) Put(x, y);
                return;
            }
            if (want == inside) return;
            int st = Native.GetWindowLong(hwnd, -16);
            int popup = unchecked((st & ~0x40000000) | (int)0x80000000), child = unchecked((st & ~(int)0x80000000) | 0x40000000);
            if (want)
            {
                Native.SetWindowLong(hwnd, -16, child);
                if (Native.SetParent(hwnd, bar) == IntPtr.Zero) { Native.SetWindowLong(hwnd, -16, popup); return; }
            }
            else
            {
                Native.SetParent(hwnd, IntPtr.Zero);
                Native.SetWindowLong(hwnd, -16, popup);
            }
            inside = want;
            Put(x, y);
            Native.SetWindowPos(hwnd, new IntPtr(want ? 0 : -1), 0, 0, 0, 0, 0x13);
        }

        // Ein Unterfenster liegt relativ zur Taskleiste
        void Put(double left, double top)
        {
            x = left;
            y = top;
            if (hwnd == IntPtr.Zero) { Left = left; Top = top; return; }
            double s = Scale;
            int px = (int)Math.Round(left * s), py = (int)Math.Round(top * s);
            RECT b;
            if (inside && Native.GetWindowRect(Bar, out b)) { px -= b.L; py -= b.T; }
            Native.SetWindowPos(hwnd, IntPtr.Zero, px, py, 0, 0, 0x15);  // ohne Groesse, Reihenfolge und Fokus
        }

        // ---------- Verschieben ----------

        int Along(Native.POINT p) { return upright ? p.Y : p.X; }
        double Scale { get { return PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11; } }
        int Begin { get { return (int)Math.Round((upright ? y : x) * Scale); } }

        // Anfang der Anzeige als Anteil der Taskleiste. So passt er auch nach einem Wechsel von Aufloesung oder Rand.
        public double? Share
        {
            get
            {
                RECT b;
                if (gaps.Count == 0 || !Native.GetWindowRect(Bar, out b)) return null;
                return ShareOf(Begin, b);
            }
        }

        static double ShareOf(int at, RECT b)
        {
            double first = b.Upright ? b.T : b.L, size = b.Upright ? b.B - b.T : b.R - b.L;
            return Math.Max(0, Math.Min(1, (at - first) / size));
        }

        void Grab()
        {
            if (gaps.Count == 0 || System.Windows.Input.Mouse.LeftButton != System.Windows.Input.MouseButtonState.Pressed || !IsMouseOver || !CaptureMouse()) return;
            moving = true;  // ab jetzt ist das Loslassen kein Klick mehr
            if (flyout != null) flyout.Close();
            Native.POINT p;
            Native.GetCursorPos(out p);
            grabbed = Along(p);
            startedAt = Begin;
            Cursor = upright ? System.Windows.Input.Cursors.SizeNS : System.Windows.Input.Cursors.SizeWE;
            ForceCursor = true;
            Outline(1);
            hover.SetResourceReference(Border.BorderBrushProperty, "Accent");
        }

        // Rahmen, ohne dass sich der Inhalt verschiebt
        void Outline(int line)
        {
            Thickness m = hover.Margin;
            double d = hover.BorderThickness.Left - line;
            hover.Margin = new Thickness(m.Left + d, m.Top + d, m.Right + d, m.Bottom + d);
            hover.BorderThickness = new Thickness(line);
        }

        void Drag()
        {
            Native.POINT p;
            RECT b;
            if (!Native.GetCursorPos(out p) || !Native.GetWindowRect(Bar, out b)) return;
            double scale = Scale, at = (startedAt + Along(p) - grabbed) / scale;
            double first = (upright ? b.T : b.L) / scale, end = (upright ? b.B : b.R) / scale - (upright ? Height : Width);
            at = Math.Max(first, Math.Min(end, at));
            if (upright) Put(x, at); else Put(at, y);
        }

        void Settle()
        {
            if (!moving) return;
            moving = false;
            ForceCursor = false;
            Cursor = null;
            Outline(0);
            Backdrop();
            Native.POINT p;
            RECT b;
            if (gone || !Native.GetCursorPos(out p) || !Native.GetWindowRect(Bar, out b)) return;
            if (b.Upright == upright && gaps.Count > 0 && Math.Abs(Begin - startedAt) > 3)
            {
                // Die Luecke unter der Maus gilt, auch wenn der Anfang der Anzeige noch ueber Symbolen liegt
                var gap = gaps.OrderBy(g => Away(g, Along(p))).First();
                int size = (int)((upright ? Height : Width) * Scale);
                App.Me.Cfg.SidePos = ShareOf(Math.Max(gap.Key, Math.Min(Begin, gap.Value - size)), b);
                App.Me.Cfg.Side = "free";
                App.Me.Cfg.Save();
            }
            App.Me.PlaceBars();
        }

        static int Away(KeyValuePair<int, int> gap, int at) { return at < gap.Key ? gap.Key - at : at > gap.Value ? at - gap.Value : 0; }

        public void Place()
        {
            if (moving) return;
            IntPtr bar = Bar;
            PresentationSource src = PresentationSource.FromVisual(this);
            RECT b;
            if (src == null || bar == IntPtr.Zero || gaps.Count == 0 || !Native.GetWindowRect(bar, out b) || b.Upright != upright) return;
            last = b;
            double scale = src.CompositionTarget.TransformToDevice.M11;

            // Was nicht in die Luecke passt, faellt von hinten weg (bleibt im Aufklappfenster sichtbar). w ist die Laenge entlang der Leiste.
            double w = 12, thick = (upright ? b.R - b.L : b.B - b.T) / scale;
            var space = new Size(upright ? Math.Max(10, thick - 6) : double.PositiveInfinity, double.PositiveInfinity);
            Func<Border, double> length = e => upright ? e.DesiredSize.Height : e.DesiredSize.Width;
            bool full = false;
            bool leading = true;
            double slot = 0;
            foreach (Border e in row.Children)
            {
                e.MinWidth = e.MinHeight = 0;
                e.Visibility = Visibility.Visible;
                e.Measure(space);
                if (rotating.Contains(e) && (e.Tag as bool?) == true) slot = Math.Max(slot, length(e));
            }
            List<Border> wheel = row.Children.Cast<Border>().Where(e => rotating.Contains(e) && (e.Tag as bool?) == true).ToList();
            Border current = wheel.Count == 0 ? null : wheel[turn % wheel.Count];
            if (current != null)
            {
                if (upright) current.MinHeight = slot; else current.MinWidth = slot;
                current.Measure(space);
            }

            bool right = App.Me.Cfg.Side == "right", free = App.Me.Cfg.Side == "free" && App.Me.Cfg.SidePos != null;
            var gap = right ? gaps[gaps.Count - 1] : gaps[0];
            var most = gaps.OrderByDescending(g => g.Value - g.Key).First();
            int wish = 0;
            if (free)
            {
                wish = (int)Math.Round((upright ? b.T : b.L) + App.Me.Cfg.SidePos.Value * (upright ? b.B - b.T : b.R - b.L));
                // Die naechste Luecke, in die wenigstens der erste Wert passt. Gemerkt bleibt der Wunsch, so kehrt die Anzeige spaeter zurueck.
                Border lead = row.Children.Cast<Border>().FirstOrDefault(e => (e.Tag as bool?) == true && (e == current || !rotating.Contains(e)));
                double need = lead == null ? 0 : w + length(lead);
                gap = gaps.Where(g => (g.Value - g.Key) / scale - 8 >= need).OrderBy(g => Away(g, wish)).DefaultIfEmpty(most).First();
            }
            // Mittige Symbole lassen senkrecht an einem Ende oft kaum Platz: dann die groesste Luecke nehmen
            else if (upright && 2 * (gap.Value - gap.Key) < most.Value - most.Key) { gap = most; right = false; }
            double room = (gap.Value - gap.Key) / scale - 8;
            foreach (Border e in row.Children)
            {
                bool fits = (e.Tag as bool?) == true && !full && (e == current || !rotating.Contains(e));
                if (fits && w + length(e) > room) { full = true; fits = false; }
                if (fits)
                {
                    w += length(e);
                    if (leading) e.BorderBrush = null;  // keine Trennlinie vor dem ersten Wert
                    else e.SetResourceReference(Border.BorderBrushProperty, "Sep");
                    leading = false;
                }
                else e.Visibility = Visibility.Collapsed;
            }
            w = Math.Ceiling(w) + 1;
            double low = gap.Key / scale + 4, high = gap.Value / scale - w - 4;
            double at = right ? high : free ? Math.Max(low, Math.Min(high, wish / scale)) : low;
            Width = upright ? thick : w;
            Height = upright ? w : thick;
            Put(upright ? b.L / scale : at, upright ? at : b.T / scale);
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
            RECT b;
            Native.GetWindowRect(Bar, out b);
            double scale = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
            flyout = new Flyout(new Rect(x, y, Width, Height), Taskbar.Edge(Bar, b), new Rect(w.L / scale, w.T / scale, (w.R - w.L) / scale, (w.B - w.T) / scale));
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
            Add(m, upright ? L.T("Unten anzeigen") : L.T("Rechts anzeigen"), App.Me.Cfg.Side == "right", delegate
            {
                App.Me.Cfg.Side = App.Me.Cfg.Side == "right" ? "left" : "right";
                App.Me.Cfg.Save();
                App.Me.PlaceBars();
            });
            Add(m, L.T("Mit Windows starten"), App.Autostart, delegate { App.Autostart = !App.Autostart; });
            m.Items.Add(new Separator());
            Add(m, L.T("Beenden"), false, App.Me.Shutdown);
            Native.SetForegroundWindow(hwnd);  // sonst schliesst das Menue nicht beim Klick daneben
            m.PlacementTarget = this;
            RECT r;
            Native.GetWindowRect(Bar, out r);
            Dock edge = Taskbar.Edge(Bar, r);
            m.Placement = edge == Dock.Top ? PlacementMode.Bottom : edge == Dock.Left ? PlacementMode.Right : edge == Dock.Right ? PlacementMode.Left : PlacementMode.Top;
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
