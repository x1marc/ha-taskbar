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
    // Eintrag der Nachrichtenliste. Nur im Speicher: Nachrichten koennen Privates enthalten.
    public class Note
    {
        public DateTime Time;
        public string Tag, Title, Text, Link, Color;
        public bool Read;   // angeklickt, zurueckgezogen oder in der Liste gesehen
    }

    // Nicht stoeren: Nachrichten und Warnungen landen nur in der Liste. Alarme und Wichtiges erscheinen trotzdem.
    public class Quiet
    {
        DateTime? until;  // UTC, MaxValue = bis zum Ausschalten
        readonly List<Note> held = new List<Note>();
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        public event Action Changed;

        public Quiet() { timer.Tick += delegate { Check(); }; }

        public bool Manual { get { return until != null && DateTime.UtcNow < until; } }

        public static bool Meeting
        {
            get
            {
                if (!App.Me.Cfg.QuietMeeting) return false;
                try { return PcSensors.InUse("microphone") || PcSensors.InUse("webcam"); }
                catch (Exception) { return false; }  // Registry nicht lesbar: lieber melden als verschlucken
            }
        }

        public bool On { get { return Manual || Meeting; } }

        // null = wieder stoeren
        public void Set(TimeSpan? time)
        {
            until = time == null ? (DateTime?)null : time == TimeSpan.MaxValue ? DateTime.MaxValue : DateTime.UtcNow + time.Value;
            timer.Start();
            Tell();
            Check();
        }

        public string Text
        {
            get
            {
                return !Manual ? L.T("Besprechung: Nachrichten erscheinen nur hier")
                    : until == DateTime.MaxValue ? L.T("Nicht stören, bis du es beendest")
                    : L.T("Nicht stören bis {0}", until.Value.ToLocalTime().ToString("HH:mm"));
            }
        }

        public void Hold(Note n)
        {
            held.Add(n);
            timer.Start();
        }

        void Tell() { if (Changed != null) Changed(); }

        void Check()
        {
            if (On) return;
            timer.Stop();
            bool ended = until != null;
            until = null;
            int n = held.Count(x => !x.Read && App.Me.Notifier.Stack.List.Contains(x));  // nicht ersetzt oder geloescht
            held.Clear();
            if (ended) Tell();
            if (n == 0) return;
            var c = new Card { Tag = "\u0001quiet", Title = "HA Taskbar", Text = n == 1 ? L.T("1 Nachricht, während du nicht gestört werden wolltest") : L.T("{0} Nachrichten, während du nicht gestört werden wolltest", n),
                Seconds = App.Me.Cfg.ButtonSeconds.Value, Silent = true, Unlisted = true };
            c.Buttons.Add(new KeyValuePair<string, Action>(L.T("Ansehen"), App.Me.OpenNews));
            App.Me.Notifier.Stack.Add(c);
        }
    }

    // Nachrichtenliste im Aufklappfenster, anstelle der Werte
    public partial class Flyout
    {
        readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        readonly Button bell = new Button();
        readonly ContentControl newsHead = new ContentControl { Focusable = false };  // bleibt beim Scrollen stehen
        readonly HashSet<Note> fresh = new HashSet<Note>();  // bleiben hervorgehoben, solange die Liste offen ist
        StackPanel list;
        bool news;

        void SetUpNews()
        {
            bell.SetResourceReference(StyleProperty, "Quiet");
            bell.Click += delegate { ShowNews(!news); };
            Action again = delegate { if (news) ShowNews(true); else ShowBell(); };
            App.Me.Notifier.Stack.Listed += again;
            App.Me.Quiet.Changed += again;
            Closed += delegate { App.Me.Notifier.Stack.Listed -= again; App.Me.Quiet.Changed -= again; };
            ShowBell();
        }

        void ShowBell()
        {
            int n = App.Me.Notifier.Stack.List.Count(x => !x.Read);
            bool quiet = App.Me.Quiet.On;
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(App.IconText(quiet ? "" : "", 14, news ? "Accent" : "Fg"));
            if (n > 0)
            {
                TextBlock count = App.Text(n.ToString(), 12, "Accent");
                count.FontWeight = FontWeights.SemiBold;
                count.Margin = new Thickness(5, 0, 0, 0);
                p.Children.Add(count);
            }
            bell.Content = p;
            string name = news ? L.T("Zurück zu den Werten") : n == 0 ? L.T("Nachrichten") : L.T("Nachrichten, {0} neu", n);
            bell.ToolTip = quiet ? name + "\n" + App.Me.Quiet.Text : name;
            AutomationProperties.SetName(bell, name);
        }

        public void ShowNews(bool on)
        {
            if (closing) return;
            if (news != on) scroll.ScrollToTop();
            news = on;
            HidePreview();
            if (on) fresh.UnionWith(App.Me.Notifier.Stack.List.Where(n => !n.Read)); else fresh.Clear();
            newsHead.Content = on ? NewsHead() : null;
            scroll.Content = on ? NewsList() : list;
            if (on) foreach (Note n in App.Me.Notifier.Stack.List) n.Read = true;
            ShowBell();
        }

        StackPanel NewsHead()
        {
            Messages stack = App.Me.Notifier.Stack;
            var p = new StackPanel { Margin = new Thickness(16, 10, 16, 0) };
            var head = new DockPanel { MinHeight = 32 };
            if (stack.List.Count > 0)
            {
                Button clear = Small(L.T("Alle löschen"), stack.ClearList);
                clear.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(clear, Dock.Right);
                head.Children.Add(clear);
            }
            TextBlock title = App.Text(L.T("Nachrichten"), 14, "Fg");
            title.FontWeight = FontWeights.SemiBold;
            head.Children.Add(title);
            p.Children.Add(head);

            Quiet quiet = App.Me.Quiet;
            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 8) };
            TextBlock state = App.Text(quiet.On ? quiet.Text : L.T("Nicht stören:"), 13, "Dim");
            state.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(state);
            if (quiet.Manual) row.Children.Add(Small(L.T("Beenden"), delegate { quiet.Set(null); }));
            else if (!quiet.On)
            {
                row.Children.Add(Small(L.T("1 Stunde"), delegate { quiet.Set(TimeSpan.FromHours(1)); }));
                row.Children.Add(Small(L.T("3 Stunden"), delegate { quiet.Set(TimeSpan.FromHours(3)); }));
                row.Children.Add(Small(L.T("Bis ich es beende"), delegate { quiet.Set(TimeSpan.MaxValue); }));
            }
            p.Children.Add(row);
            return p;
        }

        StackPanel NewsList()
        {
            List<Note> notes = App.Me.Notifier.Stack.List;
            var p = new StackPanel { Margin = new Thickness(16, 0, 16, 12) };
            if (notes.Count == 0) p.Children.Add(App.Text(L.T("Keine Nachrichten"), 13, "Dim"));
            foreach (Note n in notes) p.Children.Add(NoteRow(n));
            return p;
        }

        static Button Small(string text, Action a)
        {
            var b = new Button { Content = App.Text(text, 12, "Fg"), Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 2, 6, 2) };
            AutomationProperties.SetName(b, text);
            b.Click += delegate { a(); };
            return b;
        }

        UIElement NoteRow(Note n)
        {
            TextBlock time = App.Text(n.Time.ToString(n.Time.Date == DateTime.Today ? "HH:mm" : L.English ? "d MMM HH:mm" : "dd.MM. HH:mm", L.Culture), 12, "Dim");
            time.Margin = new Thickness(8, 0, 4, 0);
            DockPanel.SetDock(time, Dock.Right);
            var delete = new Button { Content = "✕", Width = 26, Height = 26, Padding = new Thickness(0), Margin = new Thickness(0, -4, -6, -4), ToolTip = L.T("Nachricht löschen") };
            delete.SetResourceReference(StyleProperty, "Quiet");
            AutomationProperties.SetName(delete, L.T("Nachricht löschen"));
            delete.Click += delegate { App.Me.Notifier.Stack.Delete(n); };
            DockPanel.SetDock(delete, Dock.Right);
            TextBlock title = App.Text(string.IsNullOrEmpty(n.Title) ? "Home Assistant" : n.Title, 13, fresh.Contains(n) ? "Accent" : "Fg");
            title.FontWeight = FontWeights.SemiBold;
            var top = new DockPanel();
            top.Children.Add(delete);
            top.Children.Add(time);
            top.Children.Add(title);
            TextBlock text = App.Text(n.Text, 13, "Fg");
            if (n.Color != null) ColorChoice.Apply(text, TextBlock.ForegroundProperty, n.Color);
            text.TextWrapping = TextWrapping.Wrap;
            text.MaxHeight = 160;
            var p = new StackPanel();
            p.Children.Add(top);
            p.Children.Add(text);
            var b = new Border { Child = p, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 8, 0, 8), Background = System.Windows.Media.Brushes.Transparent };
            b.SetResourceReference(Border.BorderBrushProperty, "Line");
            if (n.Link == null) return b;
            b.Cursor = Cursors.Hand;
            b.ToolTip = n.Link;
            b.MouseLeftButtonUp += delegate { App.Browse(n.Link); Finish(); };
            return b;
        }
    }
}
