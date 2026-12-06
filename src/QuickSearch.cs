using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace HaTaskbar
{
    // Schnellsuche: Name tippen, Enter. Findet alles in Home Assistant, auch was nicht in der Liste steht.
    public class QuickSearch : Window
    {
        const int Max = 8;

        class Hit
        {
            public string Id, Name, Friendly, Room;
            public EntityState State;
            public Item Own;  // steht in der Liste des Benutzers
            public Deed Deed;
        }

        readonly TextBox box = new TextBox { FontSize = 18, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0, 4, 0, 4) };
        readonly StackPanel list = new StackPanel();
        readonly TextBlock note = App.Text("", 12, "Dim");
        readonly Ask ask = new Ask();
        readonly DispatcherTimer lapse = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Ask.Seconds) };
        readonly List<Hit> all = new List<Hit>();
        List<Hit> shown = new List<Hit>();
        int loading;
        int at;
        bool closing;

        public QuickSearch()
        {
            Title = L.T("Schnellsuche");
            App.Float(this, false);
            Width = 560;
            SizeToContent = SizeToContent.Height;
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
            Top = SystemParameters.PrimaryScreenHeight * 0.2;

            TextBlock icon = App.IconText("", 18, "Dim");
            icon.Margin = new Thickness(4, 0, 12, 0);
            AutomationProperties.SetName(box, L.T("Gerät suchen"));
            var top = new DockPanel { Margin = new Thickness(12, 8, 12, 8) };
            top.Children.Add(icon);
            top.Children.Add(box);
            list.Margin = new Thickness(8, 0, 8, 0);
            note.Margin = new Thickness(16, 6, 16, 12);
            note.TextWrapping = TextWrapping.Wrap;
            var p = new StackPanel();
            p.Children.Add(top);
            p.Children.Add(list);
            p.Children.Add(note);
            Content = App.Frame(p);

            box.TextChanged += delegate { at = 0; ask.Forget(); Find(null); };
            PreviewKeyDown += Keys;
            lapse.Tick += delegate { lapse.Stop(); Draw(); };
            Closing += delegate { closing = true; lapse.Stop(); };
            Deactivated += delegate { Dispatcher.BeginInvoke(new Action(Finish)); };  // verzoegert wie beim Aufklappfenster
            Loaded += delegate { box.Focus(); Load(); };
        }

        public void Finish() { if (!closing) Close(); }

        // Jedes System fuer sich: was schon da ist, laesst sich gleich bedienen
        void Load()
        {
            note.Text = L.T("Lade …");
            HaClient[] on = App.Me.Hub.All.Where(c => c.Connection != null).ToArray();
            if (on.Length == 0) on = new[] { App.Me.Client };  // meldet, dass die Verbindung fehlt
            loading = on.Length;
            foreach (HaClient c in on) Load(c);
        }

        async void Load(HaClient c)
        {
            string err = null, place = c.Home.Id == null ? null : c.Title;
            var mine = new List<Hit>();
            try
            {
                foreach (var k in await c.GetAll())
                {
                    Item own = App.Me.Cfg.Items.FirstOrDefault(i => i.Entity == k.Key);
                    string friendly = EntityDialog.NameOf(k.Key, k.Value);
                    mine.Add(new Hit { Id = k.Key, Friendly = friendly, Name = own == null || string.IsNullOrEmpty(own.Name) ? friendly : own.Name, Room = place, State = k.Value, Own = own, Deed = Deed.For(k.Key, k.Value) });
                }
            }
            catch (Exception e) { err = e.Message; }
            loading--;
            if (closing) return;
            all.AddRange(mine);
            if (err != null && all.Count == 0 && loading == 0) { note.Text = L.T("Suche nicht möglich: ") + err; return; }
            Find(Chosen);
            if (err != null) return;
            Dictionary<string, string> rooms;
            try { rooms = await c.Rooms(false); }
            catch (Exception) { return; }  // ohne Raeume sucht es sich auch
            if (closing) return;
            string r;
            foreach (Hit h in mine) if (rooms.TryGetValue(h.Id, out r)) h.Room = r;
            Find(Chosen);
        }

        Hit Chosen { get { return at < shown.Count ? shown[at] : null; } }

        // ---------- Treffer ----------

        static int Quality(string text, string word)
        {
            int n = text == null ? -1 : text.IndexOf(word, StringComparison.CurrentCultureIgnoreCase);
            return n < 0 ? 0 : n == 0 ? 3 : !char.IsLetterOrDigit(text[n - 1]) ? 2 : 1;
        }

        // Jedes Wort muss in Name, Raum oder Entitaets-ID vorkommen. 0 = kein Treffer.
        static int Score(Hit h, string[] words)
        {
            int sum = 0;
            foreach (string w in words)
            {
                int q = Math.Max(Quality(h.Name, w), Quality(h.Friendly, w)) * 3;
                if (q == 0) q = Quality(h.Room, w) * 2;
                if (q == 0) q = Quality(Hub.Plain(h.Id), w);
                if (q == 0) return 0;
                sum += q;
            }
            return sum + (h.Deed != null ? 12 : 0) + (h.Own != null ? 8 : 0) + (h.Id.StartsWith("light.", StringComparison.Ordinal) ? 2 : 0) - (h.State.State == "unavailable" ? 30 : 0) + 100;
        }

        // keep: bleibt ausgewaehlt, wenn waehrend der Anzeige weitere Geraete eintreffen. Enter soll nichts anderes schalten als gerade noch dastand.
        void Find(Hit keep)
        {
            if (all.Count == 0) return;
            string[] words = box.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0)  // noch nichts getippt: das Schaltbare aus der eigenen Liste
                shown = App.Me.Cfg.Items.Select(i => all.FirstOrDefault(h => h.Id == i.Entity)).Where(h => h != null && h.Deed != null).Distinct().Take(Max).ToList();
            else
                shown = all.Select(h => new { h, score = Score(h, words) }).Where(x => x.score > 0).OrderByDescending(x => x.score)
                    .ThenBy(x => x.h.Name, StringComparer.CurrentCultureIgnoreCase).Take(Max).Select(x => x.h).ToList();
            if (keep != null)
            {
                if (!shown.Contains(keep)) { if (shown.Count == Max) shown.RemoveAt(Max - 1); shown.Add(keep); }
                at = shown.IndexOf(keep);
            }
            at = Math.Max(0, Math.Min(at, shown.Count - 1));
            Draw();
        }

        void Draw()
        {
            if (closing) return;
            list.Children.Clear();
            for (int n = 0; n < shown.Count; n++) list.Children.Add(Line(shown[n], n));
            note.Text = shown.Count > 0 ? L.T("↑ ↓ wählen, Enter ausführen, Esc schließen")
                : loading > 0 ? L.T("Lade …") : box.Text.Trim() == "" ? L.T("Tippe den Namen eines Geräts oder Raums") : L.T("Keine passende Entität gefunden.");
        }

        string What(Hit h)
        {
            if (h.Deed != null) return ask.Open(h.Id) ? h.Deed.Question : h.Deed.Text;
            return h.State.State == "unavailable" ? "" : h.Own != null && Format.IsCamera(h.Own) ? L.T("Bild öffnen") : L.T("Im Browser öffnen");
        }

        UIElement Line(Hit h, int n)
        {
            bool chosen = n == at;
            string d0 = h.Id.Split('.')[0];
            bool moment = d0 == "scene" || d0 == "button" || d0 == "input_button";  // deren Zustand ist nur der Zeitpunkt des letzten Ausloesens
            TextBlock value = App.Text(h.State.State == "unavailable" ? L.T("Nicht verfügbar") : moment ? "" : Format.Value(h.Own ?? new Item { Entity = h.Id }, h.State), 13, "Dim");
            value.MaxWidth = 130;
            value.HorizontalAlignment = HorizontalAlignment.Right;
            var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            right.Children.Add(value);
            if (chosen && What(h) != "")
            {
                TextBlock what = App.Text(What(h) + "  ⏎", 12, "Accent");
                if (ask.Open(h.Id)) ColorChoice.Apply(what, TextBlock.ForegroundProperty, Format.LevelColor(null, 1));
                what.HorizontalAlignment = HorizontalAlignment.Right;
                right.Children.Add(what);
            }
            var left = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            left.Children.Add(App.Text(h.Name, 14, "Fg"));
            left.Children.Add(App.Text(h.Room == null ? Hub.Plain(h.Id) : h.Room + " · " + Hub.Plain(h.Id), 12, "Dim"));
            var d = new DockPanel();
            DockPanel.SetDock(right, Dock.Right);
            d.Children.Add(right);
            d.Children.Add(left);
            // Ein Knopf, damit Sprachausgabe und Maus ihn bedienen koennen. Die Tastatur bleibt im Suchfeld.
            var b = new Button { Content = d, HorizontalContentAlignment = HorizontalAlignment.Stretch, Focusable = false, MinHeight = 48 };
            b.SetResourceReference(StyleProperty, "Quiet");
            if (chosen) b.SetResourceReference(BackgroundProperty, "Hover");
            AutomationProperties.SetName(b, h.Name + ": " + What(h));
            b.Click += delegate { at = n; Run(h); };
            return b;
        }

        // ---------- Bedienen ----------

        void Keys(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { e.Handled = true; Finish(); return; }
            if (e.Key != Key.Down && e.Key != Key.Up && e.Key != Key.Enter) return;
            e.Handled = true;
            if (shown.Count == 0) return;
            if (e.Key == Key.Enter) { if (!e.IsRepeat) Run(shown[at]); return; }
            at = (at + (e.Key == Key.Down ? 1 : shown.Count - 1)) % shown.Count;
            ask.Forget();
            Draw();
        }

        void Run(Hit h)
        {
            if (h.Deed == null)
            {
                if (h.State.State == "unavailable") { Draw(); note.Text = L.T("{0} ist gerade nicht verfügbar.", h.Name); return; }
                Finish();
                if (h.Own != null && Format.IsCamera(h.Own)) App.Me.Notifier.TogglePinned(h.Own);
                else App.Browse(h.State.From.Address + "/history?entity_id=" + Uri.EscapeDataString(Hub.Plain(h.Id)));
                return;
            }
            if (h.Deed.Question != null && !ask.Confirmed(h.Id))
            {
                lapse.Stop(); lapse.Start();
                Draw();
                return;
            }
            Finish();
            h.Deed.Run(h.Id, h.Name);
        }
    }
}
