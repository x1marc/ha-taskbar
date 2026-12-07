using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace HaTaskbar
{
    public class Card
    {
        public string Tag;            // eine neue Karte mit gleichem Tag ersetzt die alte
        public string Title, Text;
        public string Link;           // oeffnet sich beim Anklicken
        public int Seconds;           // 0 = bleibt bis zum Anklicken
        public string Color;          // fuer Rand und Text, leer = normale Nachricht
        public bool Alarm;            // auffaelligerer Ton
        public bool Always;           // auch bei Vollbild
        public bool Silent;
        public bool Soft;             // bei "Nicht stoeren" nur in die Liste
        public bool Unlisted;         // nicht in die Liste
        public Action Expired;        // Countdown: {0} im Text zaehlt herunter, danach laeuft das hier. Schliessen bricht ab.
        public readonly List<KeyValuePair<string, Action>> Buttons = new List<KeyValuePair<string, Action>>();

        internal FrameworkElement View;
        internal TextBlock Body;
        internal int Left;
        internal bool Shown;
        internal Note Note;
    }

    // Stapel von Karten unten rechts. Die Anzeigezeit laeuft nur, solange jemand am PC ist und die Karte sehen kann.
    public class Messages
    {
        const int MaxShown = 4, MaxWaiting = 50, MaxList = 50;
        public readonly List<Note> List = new List<Note>();  // zum Nachlesen, neueste zuerst
        public event Action Listed;
        readonly List<Card> cards = new List<Card>();
        readonly StackPanel panel = new StackPanel();
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly Func<IEnumerable<Window>> avoid;
        Window window;

        public Messages(Func<IEnumerable<Window>> avoid)
        {
            this.avoid = avoid;
            timer.Tick += delegate { Tick(); };
        }

        // Nur in die Liste, ohne Karte
        public Note Record(Card c)
        {
            // Nachrichten mit Tag ersetzen sich, z. B. ein Fortschritt. Eigene Hinweise (\u0001) sind jedes Mal ein neues Ereignis.
            if (c.Tag != null && c.Tag[0] != '\u0001') List.RemoveAll(x => x.Tag == c.Tag);
            var n = new Note { Time = DateTime.Now, Tag = c.Tag, Title = c.Title, Text = c.Text, Link = c.Link, Color = c.Color };
            List.Insert(0, n);
            if (List.Count > MaxList) List.RemoveAt(MaxList);
            Tell();
            return n;
        }

        public void Delete(Note n)
        {
            List.Remove(n);
            Tell();
        }

        public void ClearList()
        {
            List.Clear();
            Tell();
        }

        void Tell() { if (Listed != null) Listed(); }

        public void Add(Card c)
        {
            bool hold = c.Soft && !c.Always && App.Me.Quiet.On;
            if (hold && c.Tag != null && cards.RemoveAll(x => x.Tag == c.Tag) > 0) Update();  // die alte Fassung stuende sonst weiter da
            if (c.Expired == null && !c.Unlisted) c.Note = Record(c);
            if (hold) { App.Me.Quiet.Hold(c.Note); return; }
            c.Left = c.Seconds;
            Build(c);
            int old = c.Tag == null ? -1 : cards.FindIndex(x => x.Tag == c.Tag);
            if (old >= 0)
            {
                c.Shown = cards[old].Shown;  // Aktualisierung einer sichtbaren Karte: kein neuer Ton
                cards[old] = c;
            }
            else cards.Add(c);
            if (cards.Count > MaxWaiting) cards.RemoveAt(cards.FindIndex(x => x.Expired == null));
            Update();
            timer.Start();
        }

        public void Remove(string tag)
        {
            if (tag == null) return;  // sonst traefe es alle Karten ohne Tag
            cards.RemoveAll(c => c.Tag == tag);
            foreach (Note n in List) if (n.Tag == tag) n.Read = true;  // hat sich erledigt
            Tell();
            Update();
        }

        void Remove(Card c)
        {
            cards.Remove(c);
            if (c.Note != null) c.Note.Read = true;
            Tell();
            Update();
        }

        void Tick()
        {
            bool present = !App.Me.Pc.Locked && Native.IdleSeconds() < 60;
            var done = new List<Card>();
            foreach (Card c in cards)
            {
                bool runs = c.Expired != null || (present && c.Seconds > 0 && panel.Children.Contains(c.View) && !c.View.IsMouseOver);
                if (!runs) continue;
                if (--c.Left <= 0) done.Add(c);
                else if (c.Expired != null) c.Body.Text = string.Format(c.Text, c.Left);
            }
            foreach (Card c in done) cards.Remove(c);
            Update();
            foreach (Card c in done) if (c.Expired != null) c.Expired();
        }

        void Update()
        {
            bool full = cards.Count > 0 && Taskbar.FullscreenActive(Taskbar.Handle());
            // Wichtige zuerst, sonst in der Reihenfolge des Eintreffens. Die uebrigen ruecken nach.
            var now = cards.Where(c => c.Always || !full).OrderBy(c => c.Always ? 0 : 1).Take(MaxShown).ToList();
            if (!panel.Children.Cast<UIElement>().SequenceEqual(now.Select(c => (UIElement)c.View)))
            {
                panel.Children.Clear();
                foreach (Card c in now) panel.Children.Add(c.View);
            }
            List<Card> loud = now.Where(c => !c.Shown && !c.Silent).ToList();
            foreach (Card c in now) c.Shown = true;
            if (cards.Count == 0) timer.Stop();
            if (now.Count == 0)
            {
                if (window == null) return;
                window.Content = null;
                window.Close();
                window = null;
                return;
            }
            if (window == null) Open();
            // SND_ALIAS | SND_ASYNC | SND_NODEFAULT: Benachrichtigungs- und Alarmton aus den Windows-Einstellungen
            if (loud.Count > 0) PlaySound(loud.Any(c => c.Alarm) ? "Notification.Looping.Alarm" : "Notification.Default", IntPtr.Zero, 0x10003);
        }

        // Eigenes Fenster statt Windows-Benachrichtigung: erscheint auch, wenn diese in Windows abgeschaltet sind
        void Open()
        {
            window = new Window { Title = "HA Hinweis", SizeToContent = SizeToContent.Height, Width = 340, Content = panel };
            App.Float(window, true);
            window.SizeChanged += delegate { Place(); };
            window.Show();
        }

        // Unten rechts; steht dort ein Kamerabild, darueber oder, wenn das nicht passt, links daneben
        public void Place()
        {
            if (window == null) return;
            Rect area = SystemParameters.WorkArea;
            double w = window.ActualWidth, h = window.ActualHeight;
            var r = new Rect(area.Right - w - 12, area.Bottom - h - 12, w, h);
            foreach (Window o in avoid())
            {
                var cam = new Rect(o.Left, o.Top, o.ActualWidth, o.ActualHeight);
                if (!cam.IntersectsWith(r)) continue;
                if (cam.Top - h - 8 >= area.Top) r.Y = cam.Top - h - 8;
                else r.X = Math.Max(area.Left, cam.Left - w - 8);
            }
            window.Left = r.X;
            window.Top = Math.Max(area.Top, r.Y);
        }

        void Build(Card c)
        {
            TextBlock head = App.Text(string.IsNullOrEmpty(c.Title) ? "Home Assistant" : c.Title, 14, "Fg");
            head.FontWeight = FontWeights.SemiBold;
            TextBlock time = App.Text(DateTime.Now.ToString("HH:mm"), 12, "Dim");
            time.Margin = new Thickness(8, 0, 4, 0);
            var close = new Button { Content = "✕", Width = 28, Height = 28, Padding = new Thickness(0), Focusable = false, ToolTip = L.T("Schließen") };
            close.SetResourceReference(FrameworkElement.StyleProperty, "Quiet");
            AutomationProperties.SetName(close, L.T("Nachricht schließen"));
            close.Click += delegate { Remove(c); };
            var top = new DockPanel();
            DockPanel.SetDock(close, Dock.Right);
            DockPanel.SetDock(time, Dock.Right);
            top.Children.Add(close);
            top.Children.Add(time);
            top.Children.Add(head);

            c.Body = App.Text(c.Expired != null ? string.Format(c.Text, c.Left) : c.Text, 14, "Fg");
            if (c.Color != null) ColorChoice.Apply(c.Body, TextBlock.ForegroundProperty, c.Color);
            c.Body.TextWrapping = TextWrapping.Wrap;
            c.Body.MaxHeight = 160;
            c.Body.Margin = new Thickness(0, 0, 8, 0);
            var p = new StackPanel { Margin = new Thickness(16, 8, 8, 14) };
            p.Children.Add(top);
            p.Children.Add(c.Body);
            if (c.Buttons.Count > 0)
            {
                var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                foreach (var x in c.Buttons)
                {
                    Action run = x.Value;
                    var b = new Button { Content = App.Text(x.Key, 13, "Fg"), MaxWidth = 290, Focusable = false, Margin = new Thickness(0, 4, 8, 0) };
                    AutomationProperties.SetName(b, x.Key);
                    b.Click += delegate { Remove(c); run(); };
                    row.Children.Add(b);
                }
                p.Children.Add(row);
            }
            Border frame = App.Frame(p);
            frame.Margin = new Thickness(0, 8, 0, 0);
            ColorChoice.Apply(frame, Border.BorderBrushProperty, c.Color ?? "Accent");
            frame.ToolTip = c.Link;
            if (c.Link != null) frame.Cursor = System.Windows.Input.Cursors.Hand;
            frame.MouseLeftButtonUp += delegate
            {
                if (c.Expired != null) return;  // nicht aus Versehen abbrechen, dafuer gibt es den Knopf
                Remove(c);
                if (c.Link != null) App.Browse(c.Link);
            };
            c.View = frame;
        }

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern bool PlaySound(string name, IntPtr module, uint flags);
    }
}
