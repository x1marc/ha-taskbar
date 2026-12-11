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
    public class SettingsWindow : Window
    {
        static readonly string[][] Sizes = { new[] { "s", "Klein" }, new[] { "m", "Normal" }, new[] { "l", "Groß" } };
        static readonly string[][] Spacings = { new[] { "s", "Eng" }, new[] { "m", "Normal" }, new[] { "l", "Weit" } };
        static readonly string[][] Sides = { new[] { "left", "Links" }, new[] { "right", "Rechts" }, new[] { "free", "Frei" } };
        static readonly string[][] Clicks = { new[] { "panel", "Aufklappfenster" }, new[] { "ha", "Home Assistant im Browser" } };
        static readonly string[][] Digits = { new[] { "", "Automatisch" }, new[] { "0", "0" }, new[] { "1", "1" }, new[] { "2", "2" }, new[] { "3", "3" } };

        static readonly string[][] Widths = { new[] { "s", "Schmal" }, new[] { "m", "Normal" }, new[] { "l", "Breit" } };
        static readonly string[][] BigCharts = { new[] { "off", "Aus" }, new[] { "s", "Klein" }, new[] { "m", "Normal" }, new[] { "l", "Groß" } };
        static readonly string[][] Delays = { new[] { "0", "Sofort" }, new[] { "250", "¼ Sekunde" }, new[] { "500", "½ Sekunde" }, new[] { "1000", "1 Sekunde" }, new[] { "1500", "1½ Sekunden" }, new[] { "2000", "2 Sekunden" }, new[] { "3000", "3 Sekunden" } };
        static readonly string[][] Stays = { new[] { "5", "5 Sekunden" }, new[] { "10", "10 Sekunden" }, new[] { "15", "15 Sekunden" }, new[] { "30", "30 Sekunden" }, new[] { "60", "1 Minute" }, new[] { "120", "2 Minuten" }, new[] { "300", "5 Minuten" }, new[] { "0", "Bis zum Anklicken" } };
        static readonly string[][] Spans = { new[] { "0", "Aus" }, new[] { "6", "6 Stunden" }, new[] { "24", "24 Stunden" }, new[] { "72", "3 Tage" }, new[] { "168", "7 Tage" } };
        static readonly string[][] Turns = { new[] { "3", "3 Sekunden" }, new[] { "5", "5 Sekunden" }, new[] { "10", "10 Sekunden" }, new[] { "30", "30 Sekunden" } };
        static readonly string[][] Refreshes = { new[] { "0", "Live (Video)" }, new[] { "1", "Jede Sekunde" }, new[] { "2", "Alle 2 Sekunden" }, new[] { "5", "Alle 5 Sekunden" }, new[] { "10", "Alle 10 Sekunden" } };
        static readonly string[][] Durations = { new[] { "10", "10 Sekunden" }, new[] { "20", "20 Sekunden" }, new[] { "30", "30 Sekunden" }, new[] { "60", "1 Minute" } };
        static readonly string[][] Idles = { new[] { "1", "1 Minute" }, new[] { "5", "5 Minuten" }, new[] { "10", "10 Minuten" }, new[] { "15", "15 Minuten" }, new[] { "30", "30 Minuten" } };
        static readonly string[][] Intervals = { new[] { "30", "Alle 30 Sekunden" }, new[] { "60", "Jede Minute" }, new[] { "300", "Alle 5 Minuten" }, new[] { "900", "Alle 15 Minuten" } };
        static readonly string[][] KeyActions = { new[] { "panel", "Aufklappfenster" }, new[] { "search", "Schnellsuche" }, new[] { "ha", "Home Assistant öffnen" }, new[] { "entity", "Schalten …" } };
        static readonly string[] Switchable = { "light", "switch", "input_boolean", "fan", "scene", "script", "button", "input_button" };
        static readonly string[] TriggerDomains = { "binary_sensor", "event", "input_boolean", "input_button", "button" };

        readonly Config cfg = App.Me.Cfg;
        readonly StackPanel keys = new StackPanel();
        readonly StackPanel programs = new StackPanel();
        readonly TextBlock pcNote = App.Text("", 13, "Dim");
        readonly TextBlock updateNote = App.Text("", 13, "Dim");
        readonly Button updateButton = new Button(), newsButton = new Button { Content = L.T("Was ist neu?"), Margin = new Thickness(0, 0, 8, 0) };
        readonly StackPanel groups = new StackPanel();
        readonly TextBlock groupNote = App.Text("", 13, "Dim");
        readonly StackPanel items = new StackPanel();
        readonly HashSet<Item> open = new HashSet<Item>();  // hoechstens einer: "Mehr" schliesst den vorigen
        Action shut;                                          // schliesst den offenen Wert
        readonly TextBox search = new TextBox();
        readonly StackPanel results = new StackPanel();
        readonly DispatcherTimer apply = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        readonly DispatcherTimer find = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        readonly TabControl tabs = new TabControl();
        readonly TextBlock backupNote = App.Text("", 13, "Dim");
        readonly Slider cameraSize = new Slider { Minimum = 240, Width = 190, SmallChange = 20, LargeChange = 80, IsMoveToPointEnabled = true };
        bool syncing;
        List<KeyValuePair<string, EntityState>> all;  // gehoert zu Hub.Version = allOf
        int allOf;
        bool welcome;  // noch keine Werte: Vorschlaege von selbst zeigen, sobald die Verbindung steht

        public SettingsWindow()
        {
            Title = L.T("HA Taskbar – Einstellungen");
            Width = 800; Height = Math.Min(760, SystemParameters.WorkArea.Height); MinWidth = 790; MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = App.Ui; FontSize = 14;
            UseLayoutRounding = true;
            SetResourceReference(BackgroundProperty, "Bg");
            SetResourceReference(ForegroundProperty, "Fg");
            SourceInitialized += delegate { App.DarkTitle(this); };

            tabs.Items.Add(Tab(L.T("Werte"), Values()));
            tabs.Items.Add(Tab(L.T("Taskleiste"), Look()));
            tabs.Items.Add(Tab(L.T("Aufklappfenster"), PanelTab()));
            tabs.Items.Add(Tab(L.T("Tasten"), KeyTab()));
            tabs.Items.Add(Tab(L.T("PC"), PcTab()));
            tabs.Items.Add(Tab(L.T("Verhalten"), Behaviour()));
            tabs.Items.Add(Tab(L.T("Sicherung"), Backup()));
            tabs.Items.Add(Tab(L.T("Verbindung"), Connection()));
            tabs.SelectedIndex = !App.Me.Hub.LoggedIn ? tabs.Items.Count - 1 : 0;
            var page = new Grid();
            page.Children.Add(tabs);
            page.Children.Add(Coffee());
            Content = page;

            search.TextChanged += delegate { find.Stop(); find.Start(); };
            find.Tick += delegate { find.Stop(); Search(); };
            apply.Tick += delegate { apply.Stop(); App.Me.ItemsChanged(); };
            Action changed = delegate { Dispatcher.BeginInvoke(new Action(ShowHomes)); };
            App.Me.Hub.Changed += changed;
            App.Me.Pc.Changed += ShowPc;
            App.Me.Updates.Changed += ShowUpdate;
            App.Me.Notifier.CameraChanged += SyncCamera;
            Closed += delegate
            {
                App.Me.Hub.Changed -= changed;
                App.Me.Pc.Changed -= ShowPc;
                App.Me.Updates.Changed -= ShowUpdate;
                App.Me.Notifier.CameraChanged -= SyncCamera;
                App.Me.Keys.Apply(cfg.Hotkeys);
                find.Stop();
                foreach (HomePanel h in homes.Children.OfType<HomePanel>()) h.Cancel();
                if (apply.IsEnabled) { apply.Stop(); App.Me.ItemsChanged(); }
            };
            BuildItems();
            BuildGroups();
            BuildKeys();
            BuildPrograms();
            ShowPc();
            ShowUpdate();
            welcome = cfg.Items.Count == 0;
            Welcome();
        }

        void Welcome()
        {
            if (!welcome || App.Me.Hub.All.All(c => c.Status != Link.Online)) return;
            welcome = false;
            if (cfg.Items.Count > 0) return;
            tabs.SelectedIndex = 0;
            Ideas();
        }

        // Nach dem Wechsel der Sprache: gleicher Platz, gleicher Reiter
        public void TakePlace(SettingsWindow old)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = old.RestoreBounds.Left; Top = old.RestoreBounds.Top;
            Width = old.RestoreBounds.Width; Height = old.RestoreBounds.Height;
            WindowState = old.WindowState;
            tabs.SelectedIndex = old.tabs.SelectedIndex;
        }

        // Rechts neben den Reitern. Nur hier, nie als Einblendung.
        static Button Coffee()
        {
            TextBlock cup = App.IconText("\uEC32", 15, "Warn");
            cup.Margin = new Thickness(0, 0, 6, 0);
            var s = new StackPanel { Orientation = Orientation.Horizontal };
            s.Children.Add(cup);
            s.Children.Add(App.Text("Buy me a coffee", 13, "Dim"));
            var b = new Button { Content = s, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 8, 0), Padding = new Thickness(6, 4, 6, 4),
                ToolTip = L.T("Die App ist und bleibt kostenlos. Wenn sie dir gefällt, kannst du mir einen Kaffee ausgeben.") };
            b.SetResourceReference(StyleProperty, "Quiet");
            AutomationProperties.SetName(b, "Buy me a coffee");
            b.Click += delegate { App.Browse("https://buymeacoffee.com/x1marc"); };
            return b;
        }

        // ---------- Reiter ----------

        static TabItem Tab(string name, StackPanel p)
        {
            p.Margin = new Thickness(24, 16, 24, 24);
            return new TabItem
            {
                Header = name,
                Content = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }
            };
        }

        StackPanel Values()
        {
            var p = new StackPanel();
            var ideas = new Button { Content = L.T("Vorschläge"), ToolTip = L.T("Passende Geräte zum Anhaken"), Margin = new Thickness(8, 0, 0, 0) };
            ideas.Click += delegate { Ideas(); };
            var line = new DockPanel();
            DockPanel.SetDock(ideas, Dock.Right);
            line.Children.Add(ideas);
            line.Children.Add(search);
            p.Children.Add(Labeled(L.T("Hinzufügen"), line));
            search.ToolTip = L.T("Name oder Entitäts-ID eingeben");
            AutomationProperties.SetName(search, L.T("Entität suchen und hinzufügen"));
            p.Children.Add(results);
            p.Children.Add(Wrap(L.T("Der Schalter zeigt den Wert in der Taskleiste. Was oben steht, hat bei wenig Platz Vorrang. Zum Verschieben den Griff rechts gedrückt halten und ziehen. „Mehr“ öffnet Symbol, Farbe, Warnung und weitere Optionen.")));
            p.Children.Add(items);
            return p;
        }

        StackPanel Look()
        {
            var p = new StackPanel();
            p.Children.Add(Setting(L.T("Bildschirm"), L.T("Andere Bildschirme gehen nur, wenn Windows die Taskleiste dort zeigt: Windows-Einstellungen → Personalisierung → Taskleiste → Verhalten der Taskleiste."), ScreenPick()));
            ComboBox side = Pick(Sides, cfg.Side, v =>
            {
                if (v == "free" && cfg.SidePos == null) cfg.SidePos = App.Me.Bars[0].Share;  // erst einmal da, wo sie gerade steht
                cfg.Side = v;
            });
            Action moved = delegate { side.SelectedIndex = Array.FindIndex(Sides, o => o[0] == cfg.Side); };
            App.Me.Moved += moved;
            Closed += delegate { App.Me.Moved -= moved; };
            p.Children.Add(Setting(L.T("Position"), L.T("Zum Verschieben die Anzeige in der Taskleiste mindestens 3 Sekunden gedrückt halten, bis ein Rahmen erscheint, dann ziehen. Steht die Taskleiste am linken oder rechten Rand, heißt Links oben und Rechts unten."), side));
            p.Children.Add(Setting(L.T("Schriftgröße"), null, Pick(Sizes, cfg.Size, v => cfg.Size = v)));
            p.Children.Add(Setting(L.T("Abstand"), L.T("Platz zwischen den Werten"), Pick(Spacings, cfg.Spacing, v => cfg.Spacing = v)));
            p.Children.Add(Setting(L.T("Namen anzeigen"), L.T("Ausgeschaltet steht nur der Wert da, so passt mehr in die Leiste"), Switch(!cfg.HideLabels, v => cfg.HideLabels = !v)));
            p.Children.Add(Setting(L.T("Trennlinien"), L.T("Dünne Linie zwischen den Werten"), Switch(cfg.Separators, v => cfg.Separators = v)));
            p.Children.Add(Setting(L.T("Hintergrund"), L.T("Leicht abgesetzte Fläche hinter den Werten"), Switch(cfg.Backdrop, v => cfg.Backdrop = v)));
            p.Children.Add(Setting(L.T("Wechsel"), L.T("Takt für Werte mit „Im Wechsel zeigen“ (Werte → Mehr)"), PickInt(Turns, cfg.RotateSeconds, v => cfg.RotateSeconds = v)));
            return p;
        }

        // Der gewaehlte Bildschirm bleibt in der Liste, auch wenn er gerade nicht angeschlossen ist
        ComboBox ScreenPick()
        {
            var o = new List<string[]> { new[] { "", "Hauptbildschirm" }, new[] { "all", "Alle Bildschirme" } };
            o.AddRange(Taskbar.Others().Select(s => new[] { s.Id, s.Label }));
            if (cfg.Screen != null && o.All(x => x[0] != cfg.Screen)) o.Add(new[] { cfg.Screen, L.T("Bildschirm {0} (nicht da)", cfg.Screen) });
            return Pick(o.ToArray(), cfg.Screen, v => cfg.Screen = v == "" ? null : v);
        }

        StackPanel PanelTab()
        {
            var p = new StackPanel();
            p.Children.Add(Setting(L.T("Breite"), null, Pick(Widths, cfg.PanelWidth, v => cfg.PanelWidth = v)));
            p.Children.Add(Setting(L.T("Verlaufskurven"), L.T("Zeitraum der Kurven neben Messwerten"), PickInt(Spans, cfg.ChartHours, v => cfg.Chart = v)));
            p.Children.Add(Setting(L.T("Große Kurve"), L.T("Erscheint beim Drüberfahren. Auf der kleinen Kurve zeigt die Maus Wert und Uhrzeit jeder Stelle."), Pick(BigCharts, cfg.BigChart, v => cfg.BigChart = v)));
            p.Children.Add(Setting(L.T("Große Kurve öffnen nach"), L.T("So lange muss die Maus auf dem Messwert stehen"), PickInt(Delays, cfg.ChartDelay.Value, v => cfg.ChartDelay = v)));
            p.Children.Add(Setting(L.T("Farbe der Kurven"), L.T("Gilt für alle Werte ohne eigene Farbe. Einzeln einstellbar unter Werte → Mehr."), new ColorChoice(cfg.ChartColor, L.T("Standard"), () => "Accent", v => { cfg.ChartColor = v; Later(); })));

            Slider size = cameraSize;
            size.Maximum = Math.Max(600, Math.Min(1600, SystemParameters.WorkArea.Width - 40));
            size.Value = cfg.CameraWidth;
            AutomationProperties.SetName(size, L.T("Größe des Kamerabilds"));
            TextBlock px = App.Text(cfg.CameraWidth + " px", 13, "Dim");
            px.Width = 58;
            px.TextAlignment = TextAlignment.Right;
            size.ValueChanged += delegate
            {
                if (!syncing) cfg.CameraWidth = (int)Math.Round(size.Value / 20) * 20;
                px.Text = cfg.CameraWidth + " px";
                if (syncing) return;
                App.Me.Notifier.UpdateCamera();
                Later();
            };
            var preview = new Button { Content = L.T("Vorschau"), Margin = new Thickness(12, 0, 0, 0) };
            preview.Click += delegate
            {
                Item cam = cfg.Items.FirstOrDefault(Format.IsCamera);
                if (cam == null) App.Me.Notifier.Show(L.T("Keine Kamera"), L.T("Füge zuerst unter Werte eine Kamera hinzu."));
                else App.Me.Notifier.TogglePinned(cam);
            };
            var s = new StackPanel { Orientation = Orientation.Horizontal };
            s.Children.Add(size);
            s.Children.Add(px);
            s.Children.Add(preview);
            p.Children.Add(Setting(L.T("Größe des Kamerabilds"), L.T("Breite beim Drüberfahren und beim Einblenden"), s));
            var home = new Button { Content = L.T("Zurücksetzen") };
            home.Click += delegate { cfg.CameraX = cfg.CameraY = null; App.Me.Notifier.UpdateCamera(); Later(); };
            p.Children.Add(Setting(L.T("Platz des Kamerabilds"), L.T("Öffne die Vorschau und zieh das Bild an die gewünschte Stelle. Am Rand ziehen ändert die Größe. Zurücksetzen stellt es wieder unten rechts hin."), home));
            p.Children.Add(Setting(L.T("Kamerabild erneuern"), L.T("Live zeigt echtes Video ohne Ton. Bis es startet und bei Kameras ohne Video siehst du einzelne Bilder."),
                PickInt(Refreshes, cfg.CameraLive ? 0 : cfg.CameraRefresh, v => { cfg.CameraLive = v == 0; if (v > 0) cfg.CameraRefresh = v; })));
            p.Children.Add(Setting(L.T("Einblenden für"), L.T("Dauer, wenn Klingel oder Bewegung das Bild auslöst. Den Auslöser wählst du unter Werte → Mehr bei der Kamera."), PickInt(Durations, cfg.CameraSeconds, v => cfg.CameraSeconds = v)));
            var rooms = new Button { Content = L.T("Räume übernehmen") };
            rooms.Click += delegate { TakeRooms(rooms); };
            p.Children.Add(Setting(L.T("Gruppen"), L.T("Überschriften zum Auf- und Zuklappen. Die Gruppe eines Werts wählst du unter Werte → Mehr. Oder übernimm für Werte ohne Gruppe den Raum aus Home Assistant."), rooms));
            groupNote.Margin = new Thickness(0, 8, 0, 0);
            groupNote.TextWrapping = TextWrapping.Wrap;
            p.Children.Add(groupNote);
            groups.Margin = new Thickness(0, 8, 0, 0);
            p.Children.Add(groups);
            return p;
        }

        // ---------- Gruppen ----------

        void BuildGroups()
        {
            groups.Children.Clear();
            groupNote.Visibility = groupNote.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            for (int n = 0; n < cfg.Groups.Count; n++) groups.Children.Add(GroupRow(cfg.Groups[n], n));
        }

        UIElement GroupRow(Group g, int n)
        {
            var d = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var name = new TextBox { Text = g.Name, Width = 220 };
            AutomationProperties.SetName(name, L.T("Name der Gruppe {0}", g.Name));
            // Erst beim Verlassen: ein halb getippter Name koennte einer anderen Gruppe gleichen
            Action rename = delegate
            {
                string to = name.Text.Trim();
                if (to == "" || to == g.Name) { name.Text = g.Name; return; }
                foreach (Item i in cfg.Items.Where(x => x.Group == g.Name)) i.Group = to;
                if (cfg.Groups.Any(x => x.Name == to)) cfg.Groups.Remove(g);  // zusammenlegen
                else g.Name = to;
                GroupsChanged();
            };
            name.LostKeyboardFocus += delegate { Dispatcher.BeginInvoke(rename); };
            name.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) rename(); };
            d.Children.Add(name);
            AddRight(d, "✕", L.T("Gruppe auflösen, die Werte bleiben"), true, delegate
            {
                foreach (Item i in cfg.Items.Where(x => x.Group == g.Name)) i.Group = null;
                cfg.Groups.Remove(g);
                GroupsChanged();
            });
            AddRight(d, "↓", L.T("Nach unten"), n < cfg.Groups.Count - 1, delegate { cfg.Groups.Remove(g); cfg.Groups.Insert(n + 1, g); GroupsChanged(); });
            AddRight(d, "↑", L.T("Nach oben"), n > 0, delegate { cfg.Groups.Remove(g); cfg.Groups.Insert(n - 1, g); GroupsChanged(); });
            TextBlock who = App.Text(string.Join(", ", cfg.Items.Where(i => i.Group == g.Name).Select(i => i.Name ?? i.Entity)), 12, "Dim");
            who.Margin = new Thickness(10, 0, 10, 0);
            d.Children.Add(who);
            return d;
        }

        void GroupsChanged()
        {
            BuildGroups();
            BuildItems();
            Later();
        }

        async void TakeRooms(Button b)
        {
            b.IsEnabled = false;
            Dictionary<string, string> rooms = null;
            try { rooms = await App.Me.Hub.Rooms(); groupNote.Text = ""; }
            catch (Exception e) { groupNote.Text = L.T("Nicht möglich: ") + e.Message; }
            b.IsEnabled = true;
            if (rooms == null) { BuildGroups(); return; }
            int n = 0;
            string room;
            foreach (Item i in cfg.Items.Where(x => x.Group == null))
                if (rooms.TryGetValue(i.Entity, out room)) { cfg.PutInto(i, room); n++; }
            groupNote.Text = n == 0 ? L.T("Kein Wert ohne Gruppe hat in Home Assistant einen Raum.") : L.T("Werte mit neuer Gruppe: {0}", n);
            GroupsChanged();
        }

        // Auswahl unter Werte → Mehr. "Neue Gruppe" macht aus der Liste ein Eingabefeld.
        FrameworkElement GroupPick(Item i)
        {
            var c = new ComboBox();
            c.Items.Add(L.T("Keine Gruppe"));
            foreach (Group g in cfg.Groups) c.Items.Add(g.Name);
            c.Items.Add(L.T("Neue Gruppe …"));
            c.SelectedIndex = i.Group == null ? 0 : 1 + cfg.Groups.FindIndex(g => g.Name == i.Group);
            KeepWheel(c);
            AutomationProperties.SetName(c, L.T("Gruppe"));
            var holder = new ContentControl { Content = c, Focusable = false };
            c.SelectionChanged += delegate
            {
                if (c.SelectedIndex < c.Items.Count - 1)
                {
                    cfg.PutInto(i, c.SelectedIndex == 0 ? null : (string)c.SelectedItem);
                    BuildGroups();
                    Later();
                    return;
                }
                var t = new TextBox { ToolTip = L.T("Name der neuen Gruppe, mit Enter übernehmen") };
                AutomationProperties.SetName(t, L.T("Name der neuen Gruppe"));
                bool done = false;
                Action take = delegate
                {
                    if (done) return;
                    done = true;
                    if (t.Text.Trim() != "") cfg.PutInto(i, t.Text);
                    GroupsChanged();
                };
                t.LostKeyboardFocus += delegate { Dispatcher.BeginInvoke(take); };
                t.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) take(); };
                t.Loaded += delegate { t.Focus(); };
                Dispatcher.BeginInvoke(new Action(delegate { holder.Content = t; }));  // die Liste klappt gerade noch zu
            };
            return holder;
        }

        // Das Kamerafenster wurde mit der Maus verstellt
        void SyncCamera()
        {
            syncing = true;
            cameraSize.Value = cfg.CameraWidth;
            syncing = false;
        }

        // ---------- Sicherung ----------

        StackPanel Backup()
        {
            var p = new StackPanel();
            var save = new Button { Content = L.T("Speichern …") };
            save.Click += delegate { SaveBackup(); };
            p.Children.Add(Setting(L.T("Einstellungen sichern"), L.T("Alle Werte, Farben, Tasten und Ansichten in einer Datei. Zugangsdaten sind nicht enthalten."), save));
            var load = new Button { Content = L.T("Datei wählen …") };
            load.Click += delegate { LoadBackup(); };
            p.Children.Add(Setting(L.T("Einstellungen wiederherstellen"), L.T("Ersetzt die jetzigen Einstellungen. Die Anmeldung und die Meldung dieses PCs bleiben, wie sie sind."), load));
            backupNote.TextWrapping = TextWrapping.Wrap;
            backupNote.Margin = new Thickness(0, 12, 0, 0);
            p.Children.Add(backupNote);
            return p;
        }

        public void ShowBackup(string message)
        {
            tabs.SelectedIndex = tabs.Items.Count - 2;
            backupNote.Text = message;
        }

        void SaveBackup()
        {
            var d = new Microsoft.Win32.SaveFileDialog
            {
                Title = L.T("Einstellungen sichern"), Filter = L.T("Sicherung (*.json)|*.json"), DefaultExt = ".json",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                FileName = "HA Taskbar " + DateTime.Now.ToString("yyyy-MM-dd") + ".json"
            };
            if (d.ShowDialog(this) != true) return;
            // Nicht die laufende Konfiguration ueberschreiben, darin steht die Anmeldung
            if (string.Equals(System.IO.Path.GetFullPath(d.FileName), System.IO.Path.GetFullPath(cfg.FilePath), StringComparison.OrdinalIgnoreCase))
            {
                backupNote.Text = L.T("Nicht gesichert: Diese Datei benutzt die App selbst. Bitte einen anderen Namen wählen.");
                return;
            }
            try { cfg.Export(d.FileName); backupNote.Text = L.T("Gesichert: ") + d.FileName; }
            catch (Exception e) { backupNote.Text = L.T("Nicht gesichert: ") + e.Message; }
        }

        void LoadBackup()
        {
            var d = new Microsoft.Win32.OpenFileDialog
            {
                Title = L.T("Einstellungen wiederherstellen"), Filter = L.T("Sicherung (*.json)|*.json"),
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            };
            if (d.ShowDialog(this) != true) return;
            string undo = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(cfg.FilePath), "vor-wiederherstellung.json");
            try
            {
                Config c = Config.ReadBackup(d.FileName);
                if (MessageBox.Show(this, L.T("Die Sicherung enthält {0} Werte und {1} Tastenkürzel.\n\nJetzige Einstellungen ersetzen?", c.Items.Count, c.Hotkeys.Count),
                    L.T("Wiederherstellen"), MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
                apply.Stop();
                // Wer gerade den letzten Rueckweg einspielt, behaelt die Datei, bis sie gelesen ist (oben schon geschehen)
                cfg.Export(undo);
                cfg.Restore(c);
            }
            catch (Exception e) { backupNote.Text = L.T("Nicht wiederhergestellt: ") + e.Message; return; }
            App.Me.Reload(L.T("Wiederhergestellt. Der Stand davor liegt in ") + undo);
        }

        StackPanel KeyTab()
        {
            var p = new StackPanel();
            p.Children.Add(Wrap(L.T("Kürzel gelten überall in Windows. Klicke in das Feld und drücke die gewünschte Kombination.")));
            p.Children.Add(keys);
            var add = new Button { Content = L.T("Kürzel hinzufügen"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            add.Click += delegate { cfg.Hotkeys.Add(new Hotkey { Action = "entity" }); BuildKeys(); Later(); };
            p.Children.Add(add);
            return p;
        }

        StackPanel PcTab()
        {
            var p = new StackPanel();
            p.Children.Add(Setting(L.T("Diesen PC an Home Assistant melden"),
                L.T("Legt dort das Gerät „{0}“ an, mit Aktiv, Gesperrt, Akku, Lädt und dem, was du unten wählst. Eingaben werden nie übertragen.", Environment.MachineName),
                Switch(cfg.PcEnabled, v => { cfg.PcEnabled = v; App.Me.Pc.Reset(); ShowPc(); })));
            if (cfg.More.Count > 0) p.Children.Add(Wrap(L.T("Der PC meldet sich nur bei „{0}“.", HaClient.TitleOf(cfg))));
            pcNote.TextWrapping = TextWrapping.Wrap;
            pcNote.Margin = new Thickness(0, 12, 0, 8);
            p.Children.Add(pcNote);
            p.Children.Add(Setting(L.T("Nachrichten anzeigen"),
                L.T("Home Assistant schickt sie mit der Aktion {0}. Der PC muss dafür an sein.", "notify.mobile_app_" + System.Text.RegularExpressions.Regex.Replace(Environment.MachineName.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_')),
                Switch(!cfg.PcNoMessages, v => { cfg.PcNoMessages = !v; App.Me.Pc.Refresh(); })));
            p.Children.Add(Setting(L.T("Ton bei Nachrichten"), null, Switch(!cfg.PcSilent, v => cfg.PcSilent = !v)));
            p.Children.Add(Setting(L.T("Befehle erlauben"), L.T("Automationen dürfen den PC sperren, herunterfahren, neu starten und in den Energiesparmodus schicken, den Bildschirm ausschalten, Ton und Medien steuern, Webseiten öffnen und die Programme unten starten."),
                Switch(cfg.PcCommands, v => { cfg.PcCommands = v; App.Me.Pc.Refresh(); })));
            var add = new Button { Content = L.T("Hinzufügen …") };
            add.Click += delegate { AddProgram(); };
            p.Children.Add(Setting(L.T("Programme, die Home Assistant starten darf"), L.T("Der Befehl command_launch_app nennt den Namen aus dieser Liste. Andere Programme startet er nicht."), add));
            p.Children.Add(programs);
            p.Children.Add(Setting(L.T("Inaktiv nach"), L.T("So lange ohne Maus und Tastatur gilt der PC noch als benutzt"), PickInt(Idles, cfg.PcIdleMinutes, v => cfg.PcIdleMinutes = v)));
            p.Children.Add(Setting(L.T("Messwerte senden"), L.T("Auslastung, Netzwerk, Speicherplatz und Windows. Alles andere wird sofort gemeldet."), PickInt(Intervals, cfg.PcSeconds, v => { cfg.PcSeconds = v; App.Me.Pc.Refresh(); })));
            foreach (string[] g in PcSensors.Groups)
            {
                string key = g[0];
                p.Children.Add(Setting(L.T(g[1]), L.T(g[2]), Switch(cfg.PcGroups.Contains(key), v =>
                {
                    cfg.PcGroups.Remove(key);
                    if (v) cfg.PcGroups.Add(key);
                    App.Me.Pc.Refresh();
                })));
            }
            return p;
        }

        void AddProgram()
        {
            var d = new Microsoft.Win32.OpenFileDialog
            {
                Title = L.T("Programm wählen"), Filter = L.T("Programme und Verknüpfungen|*.exe;*.lnk;*.url;*.bat;*.cmd|Alle Dateien|*.*"),
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                DereferenceLinks = false  // eine Verknuepfung bringt ihre Parameter mit
            };
            if (d.ShowDialog(this) != true) return;
            string name = System.IO.Path.GetFileNameWithoutExtension(d.FileName), free = name;
            for (int n = 2; cfg.PcPrograms.Any(x => string.Equals(x.Name, free, StringComparison.OrdinalIgnoreCase)); n++) free = name + " " + n;
            cfg.PcPrograms.Add(new PcProgram { Name = free, Path = d.FileName });
            BuildPrograms();
            Later();
        }

        void BuildPrograms()
        {
            programs.Children.Clear();
            foreach (PcProgram one in cfg.PcPrograms)
            {
                PcProgram x = one;
                var d = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
                TextBox name = Input(x.Name, 190, v => x.Name = v);
                AutomationProperties.SetName(name, L.T("Name des Programms"));
                d.Children.Add(name);
                AddRight(d, "✕", L.T("Programm entfernen"), true, delegate { cfg.PcPrograms.Remove(x); BuildPrograms(); Later(); });
                TextBlock path = App.Text(x.Path, 12, "Dim");
                path.TextTrimming = TextTrimming.CharacterEllipsis;
                path.VerticalAlignment = VerticalAlignment.Center;
                path.Margin = new Thickness(12, 0, 8, 0);
                path.ToolTip = x.Path;
                d.Children.Add(path);
                programs.Children.Add(d);
            }
        }

        void ShowPc()
        {
            pcNote.Text = App.Me.Pc.Message != "" ? App.Me.Pc.Message
                : cfg.PcEnabled ? L.T("Wird angemeldet …")
                : cfg.PcHook != null ? L.T("Ausgeschaltet. Das Gerät bleibt in Home Assistant, bis du es dort unter „Mobile App“ löschst.") : "";
        }

        StackPanel Behaviour()
        {
            var p = new StackPanel();
            p.Children.Add(Setting(L.T("Sprache"), L.English ? "Sprache der App" : "Language", Pick(L.Choices, L.Code, v =>
            {
                cfg.Language = v;
                Dispatcher.BeginInvoke(new Action(App.Me.ChangeLanguage));  // dieses Fenster wird dabei ersetzt
            })));
            p.Children.Add(Setting(L.T("Mit Windows starten"), null, Switch(App.Autostart, v => App.Autostart = v)));
            p.Children.Add(Setting(L.T("Klick öffnet"), L.T("Das andere erreichst du per Rechtsklick"), Pick(Clicks, cfg.Click, v => cfg.Click = v)));
            var path = Input(cfg.StartPath, 220, v => cfg.StartPath = v);
            path.ToolTip = L.T("Leer lassen für die Startseite");
            p.Children.Add(Setting(L.T("Seite in Home Assistant"), L.T("Dashboard, das sich im Browser öffnet, z. B. /lovelace/0"), path));
            p.Children.Add(Setting(L.T("Bei Vollbild ausblenden"), L.T("Für Spiele und Videos"), Switch(!cfg.KeepFullscreen, v => cfg.KeepFullscreen = !v)));
            p.Children.Add(Setting(L.T("Warnfarbe"), L.T("Für Werte, die warnen, und für Hinweise. Einzeln einstellbar unter Werte → Mehr."), new ColorChoice(cfg.WarnColor, L.T("Standard"), () => "Warn", v => { cfg.WarnColor = v; Later(); })));
            p.Children.Add(Setting(L.T("Alarmfarbe"), L.T("Für die zweite Stufe. Ab wann ein Wert Alarm gibt, stellst du unter Werte → Mehr ein."), new ColorChoice(cfg.AlarmColor, L.T("Standard"), () => "Alarm", v => { cfg.AlarmColor = v; Later(); })));
            var test = new Button { Content = L.T("Testen") };
            test.Click += delegate { App.Me.Notifier.Show("HA Taskbar", L.T("So sieht ein Hinweis aus.")); };
            p.Children.Add(Setting(L.T("Hinweise bei Warnung"), L.T("Je Wert einschaltbar unter Werte → Mehr. Höchstens alle 10 Minuten pro Wert, nicht bei Vollbild."), test));
            var alarm = new Button { Content = L.T("Testen") };
            alarm.Click += delegate { App.Me.Notifier.ShowAlarm("HA Taskbar", L.T("Alarm: So sieht ein Alarm aus."), null); };
            p.Children.Add(Setting(L.T("Hinweise bei Alarm"), L.T("Erscheinen auch bei Vollbild. Höchstens alle 10 Minuten pro Wert."), alarm));
            p.Children.Add(Setting(L.T("Ton bei Alarm"), null, Switch(!cfg.AlarmSilent, v => cfg.AlarmSilent = !v)));
            p.Children.Add(Setting(L.T("Alarm anzeigen für"), null, PickInt(Stays, cfg.AlarmSeconds, v => cfg.AlarmSeconds = v)));
            p.Children.Add(Setting(L.T("Benachrichtigungen anzeigen für"), L.T("Gilt für Warnungen und Nachrichten aus Home Assistant. Mit der Maus darauf bleiben sie stehen."), PickInt(Stays, cfg.MessageSeconds.Value, v => cfg.MessageSeconds = v)));
            p.Children.Add(Setting(L.T("Mit Knöpfen anzeigen für"), L.T("Für Nachrichten, auf die du antworten kannst"), PickInt(Stays, cfg.ButtonSeconds.Value, v => cfg.ButtonSeconds = v)));
            p.Children.Add(Setting(L.T("Nicht stören bei Besprechungen"), L.T("Solange ein Programm Mikrofon oder Kamera benutzt, stehen Nachrichten und Warnungen nur in der Liste hinter der Glocke im Aufklappfenster. Alarme erscheinen trotzdem."),
                Switch(cfg.QuietMeeting, v => cfg.QuietMeeting = v)));
            p.Children.Add(Setting(L.T("Neue Versionen melden"), L.T("Fragt beim Start und dann einmal am Tag bei GitHub nach. Daten aus deinem Home Assistant gehen dabei nicht mit."),
                Switch(!cfg.NoUpdateCheck, v => { cfg.NoUpdateCheck = !v; if (v) App.Me.Updates.Check(); })));
            updateNote.Margin = new Thickness(0, 0, 12, 0);
            updateButton.Click += delegate
            {
                Updates u = App.Me.Updates;
                if (u.CanInstall) u.Install();
                else if (u.Newer != null) App.Browse(Updates.Page);
                else u.Check();
            };
            newsButton.Click += delegate { App.Browse(Updates.Page); };
            var now = new StackPanel { Orientation = Orientation.Horizontal };
            now.Children.Add(updateNote);
            now.Children.Add(newsButton);
            now.Children.Add(updateButton);
            p.Children.Add(Setting(L.T("Version {0}", Updates.Current), null, now));
            return p;
        }

        void ShowUpdate()
        {
            Updates u = App.Me.Updates;
            updateNote.Text = u.Note;
            newsButton.Visibility = u.CanInstall ? Visibility.Visible : Visibility.Collapsed;
            newsButton.IsEnabled = !u.Busy;
            updateButton.Content = u.CanInstall ? L.T("Jetzt installieren") : u.Newer != null ? L.T("Herunterladen") : L.T("Jetzt prüfen");
            updateButton.IsEnabled = !u.Busy;
        }

        // ---------- Verbindung ----------

        readonly StackPanel homes = new StackPanel();

        StackPanel Connection()
        {
            var p = new StackPanel();
            p.Children.Add(homes);
            BuildHomes();
            return p;
        }

        void BuildHomes()
        {
            foreach (HomePanel h in homes.Children.OfType<HomePanel>()) h.Cancel();
            homes.Children.Clear();
            foreach (Home h in cfg.Homes)
            {
                if (h.Id != null)
                {
                    var line = new Border { Height = 1, Margin = new Thickness(0, 20, 0, 20) };
                    line.SetResourceReference(Border.BackgroundProperty, "Line");
                    homes.Children.Add(line);
                }
                homes.Children.Add(new HomePanel(h, HomeChanged));
            }
            var add = new Button { Content = L.T("Weiteres Home Assistant hinzufügen") };
            add.Click += delegate
            {
                cfg.AddHome();
                App.Me.ItemsChanged();
                BuildHomes();
                Dispatcher.BeginInvoke(new Action(delegate { ((FrameworkElement)homes.Children[homes.Children.Count - 1]).BringIntoView(); }), DispatcherPriority.Loaded);
            };
            var s = (FrameworkElement)Setting(L.T("Noch ein System"), L.T("Zum Beispiel in der Ferienwohnung oder bei den Eltern. Seine Werte stehen neben deinen, mit eigener Überschrift."), add);
            s.Margin = new Thickness(0, 20, 0, 0);
            homes.Children.Add(s);
        }

        void HomeChanged(bool gone)
        {
            all = null;
            if (gone) { BuildHomes(); BuildGroups(); BuildKeys(); }
            BuildItems();
            Later();
        }

        void ShowHomes()
        {
            foreach (HomePanel h in homes.Children.OfType<HomePanel>()) h.ShowStatus();
            Welcome();
        }

        // ---------- Bausteine ----------

        public static TextBlock Wrap(string s)
        {
            TextBlock t = App.Text(s, 13, "Dim");
            t.TextWrapping = TextWrapping.Wrap;
            t.Margin = new Thickness(0, 4, 0, 12);
            return t;
        }

        public static UIElement Labeled(string label, FrameworkElement e)
        {
            var d = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            d.Children.Add(new Border { Width = 100, Child = App.Text(label, 14, "Fg") });
            d.Children.Add(e);
            AutomationProperties.SetName(e, label);
            return d;
        }

        static UIElement Setting(string title, string hint, FrameworkElement control)
        {
            var d = new DockPanel { MinHeight = 60 };
            control.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(control, title);
            DockPanel.SetDock(control, Dock.Right);
            d.Children.Add(control);
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, 24, 8) };
            t.Children.Add(App.Text(title, 14, "Fg"));
            if (hint != null)
            {
                TextBlock h = App.Text(hint, 12, "Dim");
                h.TextWrapping = TextWrapping.Wrap;
                t.Children.Add(h);
            }
            d.Children.Add(t);
            var b = new Border { Child = d, BorderThickness = new Thickness(0, 0, 0, 1) };
            b.SetResourceReference(Border.BorderBrushProperty, "Line");
            return b;
        }

        void Later() { apply.Stop(); apply.Start(); }

        CheckBox Switch(bool on, Action<bool> set)
        {
            var c = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
            // Checked statt Click: greift auch bei Bedienung ueber Sprachausgabe und Co.
            RoutedEventHandler h = delegate { set(c.IsChecked == true); Later(); };
            c.Checked += h;
            c.Unchecked += h;
            return c;
        }

        TextBox Input(string text, double width, Action<string> set)
        {
            var t = new TextBox { Text = text ?? "", Width = width };
            t.TextChanged += delegate { set(t.Text.Trim() == "" ? null : t.Text.Trim()); Later(); };
            return t;
        }

        TextBox StateInput(string text, Action<string> set)
        {
            TextBox t = Input(text, 170, set);
            t.ToolTip = L.T("Für Werte ohne Zahl, z. B. Offen, An oder on");
            return t;
        }

        TextBox NumberInput(double? value, Action<double?> set)
        {
            var t = new TextBox { Text = value == null ? "" : value.Value.ToString(L.Culture), Width = 170 };
            t.TextChanged += delegate
            {
                double? v = Format.Parse(t.Text);
                bool bad = v == null && t.Text.Trim() != "";
                t.SetResourceReference(BorderBrushProperty, bad ? "Warn" : "Line");
                t.ToolTip = bad ? L.T("Bitte eine Zahl eingeben") : null;
                set(v);
                Later();
            };
            return t;
        }

        ComboBox PickInt(string[][] options, int value, Action<int> set)
        {
            return Pick(options, value.ToString(), v => set(int.Parse(v)));
        }

        // Knopf, der die gewaehlte Entitaet zeigt und die Auswahl oeffnet
        Button Choose(string title, string current, string[] domains, Action<string, string> set)
        {
            var b = new Button { Content = App.Text(current == null ? L.T("Wählen …") : App.Me.Hub.Label(current), 13, "Fg"), ToolTip = current == null ? null : App.Me.Hub.Label(current) };
            b.Click += delegate
            {
                var d = new EntityDialog(this, title, domains);
                if (d.ShowDialog() != true) return;
                b.Content = App.Text(App.Me.Hub.Label(d.Entity), 13, "Fg");
                b.ToolTip = App.Me.Hub.Label(d.Entity);
                set(d.Entity, d.EntityName);
                Later();
            };
            return b;
        }

        // options: je { Wert, Beschriftung, ... }
        ComboBox Pick(string[][] options, string value, Action<string> set)
        {
            var c = new ComboBox { Width = 220 };
            foreach (string[] o in options) c.Items.Add(L.T(o[1]));
            c.SelectedIndex = Math.Max(0, Array.FindIndex(options, o => o[0] == (value ?? "")));
            c.SelectionChanged += delegate { set(options[c.SelectedIndex][0]); Later(); };
            KeepWheel(c);
            return c;
        }

        // Mausrad soll die Seite scrollen, nicht unbemerkt die Auswahl aendern
        public static void KeepWheel(ComboBox c)
        {
            c.PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                if (c.IsDropDownOpen) return;
                e.Handled = true;
                var up = c.Parent as UIElement;
                if (up != null) up.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
            };
        }

        // ---------- Werte ----------

        void BuildItems()
        {
            items.Children.Clear();
            shut = null;
            if (cfg.Items.Count == 0) items.Children.Add(Wrap(L.T("Noch keine Werte. Suche oben nach einem Gerät oder klicke auf „Vorschläge“.")));
            foreach (Item i in cfg.Items) items.Children.Add(ItemRow(i));
        }

        UIElement ItemRow(Item i)
        {
            var d = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            CheckBox bar = Switch(i.Bar, v => i.Bar = v);
            bar.Margin = new Thickness(0, 0, 10, 0);
            bar.ToolTip = L.T("In der Taskleiste zeigen");
            AutomationProperties.SetName(bar, L.T("{0} in der Taskleiste zeigen", i.Name));
            d.Children.Add(bar);
            TextBlock icon = App.IconText(Format.Glyph(i), 16, "Fg");
            icon.TextAlignment = TextAlignment.Center;
            d.Children.Add(new Border { Width = 26, Margin = new Thickness(0, 0, 4, 0), Child = icon });
            var name = new TextBox { Text = i.Name, Width = 170 };
            AutomationProperties.SetName(name, L.T("Name für {0}", App.Me.Hub.Label(i.Entity)));
            name.TextChanged += delegate { i.Name = name.Text; Later(); };
            d.Children.Add(name);

            var box = new StackPanel();
            AddRight(d, "✕", L.T("Entfernen"), true, delegate { cfg.Items.Remove(i); open.Remove(i); BuildItems(); Later(); });
            Grip(d, box, i);
            Button more = null;
            Action close = delegate
            {
                if (!open.Remove(i)) return;
                box.Children.RemoveAt(1);
                more.Content = L.T("Mehr");
            };
            more = AddRight(d, open.Contains(i) ? L.T("Weniger") : L.T("Mehr"), L.T("Weitere Optionen für {0}", i.Name), true, delegate
            {
                if (open.Contains(i)) { close(); shut = null; return; }
                if (shut != null) shut();
                open.Add(i);
                shut = close;
                box.Children.Add(Details(i, icon));
                more.Content = L.T("Weniger");
                Dispatcher.BeginInvoke(new Action(box.BringIntoView), DispatcherPriority.Loaded);  // der vorige kann darueber zugeklappt sein
            });
            more.Width = 76;
            if (open.Contains(i)) shut = close;
            TextBlock id = App.Text(App.Me.Hub.Label(i.Entity), 12, "Dim");
            id.Margin = new Thickness(10, 0, 10, 0);
            id.ToolTip = App.Me.Hub.Label(i.Entity);
            d.Children.Add(id);

            box.Children.Add(d);
            if (open.Contains(i)) box.Children.Add(Details(i, icon));
            return box;
        }

        UIElement Details(Item i, TextBlock icon)
        {
            var g = new Grid { Margin = new Thickness(16, 12, 16, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            g.ColumnDefinitions.Add(new ColumnDefinition());

            Field(g, L.T("Symbol"), Pick(Format.Icons, i.Icon, v =>
            {
                i.Icon = v;
                icon.Text = Format.Glyph(i);
                icon.Visibility = icon.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            }));
            if (Format.IsCamera(i))
            {
                Field(g, L.T("Gruppe"), GroupPick(i));
                Field(g, L.T("Im Aufklappfenster"), Switch(!i.HidePanel, v => i.HidePanel = !v));
                g.Children.Add(new Border());
                Field(g, L.T("Einblenden bei"), Choose(L.T("Auslöser für das Kamerabild"), i.Trigger, TriggerDomains, (id, n) => { i.Trigger = id; }));
                var none = new Button { Content = L.T("Kein Auslöser") };
                none.Click += delegate { i.Trigger = null; BuildItems(); Later(); };
                Field(g, "", none);
                return Frame(g);
            }
            Field(g, L.T("Farbe"), Pick(Format.Colors, i.Color, v => i.Color = v));
            Field(g, L.T("Gruppe"), GroupPick(i));
            Field(g, L.T("Im Aufklappfenster"), Switch(!i.HidePanel, v => i.HidePanel = !v));
            if (Deed.Possible(i.Entity))
            {
                CheckBox tap = Switch(i.Tap, v => i.Tap = v);
                tap.ToolTip = L.T("Ein Klick auf den Wert in der Taskleiste schaltet sofort. Schlösser und Tore fragen vor dem Öffnen nach.");
                Field(g, L.T("Klick in der Leiste schaltet"), tap);
                g.Children.Add(new Border());  // rechts frei, damit die Paare darunter nebeneinander bleiben
            }
            Field(g, L.T("Anzeigen"), Pick(Attributes(i), i.Attribute, v => i.Attribute = v == "" ? null : v));
            Field(g, L.T("Nachkommastellen"), Pick(Digits, i.Decimals == null ? "" : i.Decimals.ToString(), v => i.Decimals = v == "" ? (int?)null : int.Parse(v)));
            TextBox unit = Input(i.Unit, 170, v => i.Unit = v);
            unit.ToolTip = L.T("Leer lassen für die Einheit aus Home Assistant");
            Field(g, L.T("Eigene Einheit"), unit);
            Field(g, L.T("Einheit anzeigen"), Switch(!i.HideUnit, v => i.HideUnit = !v));
            Field(g, L.T("Warnen ab"), NumberInput(i.WarnAbove, v => i.WarnAbove = v));
            Field(g, L.T("Warnen bis"), NumberInput(i.WarnBelow, v => i.WarnBelow = v));
            Field(g, L.T("Warnen bei Text"), StateInput(i.WarnState, v => i.WarnState = v));
            Field(g, L.T("Warnfarbe"), new ColorChoice(i.WarnColor, L.T("Wie eingestellt"), () => Format.LevelColor(null, 1), v => { i.WarnColor = v; Later(); }));
            Field(g, L.T("Alarm ab"), NumberInput(i.AlarmAbove, v => i.AlarmAbove = v));
            Field(g, L.T("Alarm bis"), NumberInput(i.AlarmBelow, v => i.AlarmBelow = v));
            Field(g, L.T("Alarm bei Text"), StateInput(i.AlarmState, v => i.AlarmState = v));
            Field(g, L.T("Alarmfarbe"), new ColorChoice(i.AlarmColor, L.T("Wie eingestellt"), () => Format.LevelColor(null, 2), v => { i.AlarmColor = v; Later(); }));
            Field(g, L.T("Hinweis bei Warnung"), Switch(i.Notify, v => i.Notify = v));
            Field(g, L.T("Hinweis bei Alarm"), Switch(!i.AlarmQuiet, v => i.AlarmQuiet = !v));
            Field(g, L.T("Leiste: nur bei Warnung oder Alarm"), Switch(i.OnlyWarn, v => i.OnlyWarn = v));
            Field(g, L.T("Im Wechsel zeigen"), Switch(i.Rotate, v => i.Rotate = v));
            Field(g, L.T("Verlaufskurve"), Switch(!i.HideChart, v => i.HideChart = !v));
            Field(g, L.T("Kurvenfarbe"), new ColorChoice(i.ChartColor, L.T("Wie eingestellt"), () => Format.ChartColor(i, false), v => { i.ChartColor = v; Later(); }));
            return Frame(g);
        }

        static UIElement Frame(Grid g)
        {
            var b = new Border { Child = g, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 0, 12) };
            b.SetResourceReference(Border.BorderBrushProperty, "Line");
            return b;
        }

        // Fuellt das Raster abwechselnd links und rechts
        static void Field(Grid g, string label, FrameworkElement e)
        {
            int n = g.Children.Count;
            if (n % 2 == 0) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var d = new DockPanel { MinHeight = 34, Margin = new Thickness(0, 0, 0, 6) };
            if (!(e is CheckBox)) e.Width = 170;
            AutomationProperties.SetName(e, label);
            DockPanel.SetDock(e, Dock.Right);
            d.Children.Add(e);
            TextBlock t = App.Text(label, 13, "Fg");
            t.TextWrapping = TextWrapping.Wrap;
            t.Margin = new Thickness(0, 0, 8, 0);
            d.Children.Add(t);
            Grid.SetRow(d, n / 2);
            Grid.SetColumn(d, n % 2 * 2);
            g.Children.Add(d);
        }

        static string[][] Attributes(Item i)
        {
            var list = new List<string[]> { new[] { "", "Zustand" } };
            EntityState s = App.Me.Hub.Get(i.Entity);
            if (s != null)
                foreach (var a in s.Attr.OrderBy(k => k.Key, StringComparer.Ordinal))
                    if (a.Value != null && (a.Value is string || a.Value.GetType().IsPrimitive || a.Value is decimal) &&
                        a.Key != "friendly_name" && a.Key != "icon" && a.Key != "entity_picture" && a.Key != "attribution")
                        list.Add(new[] { a.Key, a.Key });
            if (!string.IsNullOrEmpty(i.Attribute) && list.All(x => x[0] != i.Attribute)) list.Add(new[] { i.Attribute, i.Attribute });
            return list.ToArray();
        }

        // ---------- Tasten ----------

        void BuildKeys()
        {
            keys.Children.Clear();
            foreach (Hotkey k in cfg.Hotkeys) keys.Children.Add(KeyRow(k));
        }

        UIElement KeyRow(Hotkey k)
        {
            TextBlock note = App.Text("", 12, "Warn");
            note.TextWrapping = TextWrapping.Wrap;
            note.Margin = new Thickness(0, 2, 0, 0);
            Action<string> say = s => { note.Text = s; note.Visibility = s == "" ? Visibility.Collapsed : Visibility.Visible; };
            say(App.Me.Keys.Taken.Contains(k) ? L.T("Dieses Kürzel benutzt schon ein anderes Programm") : "");

            var d = new DockPanel();
            var box = new TextBox { Text = Hotkeys.Text(k), Width = 190, IsReadOnly = true, IsReadOnlyCaretVisible = false };
            AutomationProperties.SetName(box, L.T("Tastenkürzel"));
            // Aufnahme erst auf Klick oder Enter: beim Reiterwechsel bekommt das erste Feld von selbst den Fokus
            bool capture = false;
            Action start = delegate { capture = true; App.Me.Keys.Clear(); box.Text = L.T("Kombination drücken …"); };
            // Verzoegert: aendert sich der Text schon beim Loslassen, gibt das Textfeld die Maus nicht mehr frei
            box.PreviewMouseLeftButtonUp += delegate { Dispatcher.BeginInvoke(new Action(delegate { if (!capture && box.IsKeyboardFocused) start(); })); };
            box.LostKeyboardFocus += delegate
            {
                if (!capture) return;
                capture = false;
                box.Text = Hotkeys.Text(k);
                App.Me.Keys.Apply(cfg.Hotkeys);
                if (App.Me.Keys.Taken.Contains(k)) say(L.T("Dieses Kürzel benutzt schon ein anderes Programm"));
            };
            box.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                Key key = e.Key == Key.System ? e.SystemKey : e.Key;
                int mods = (int)Keyboard.Modifiers;  // gleiche Werte wie bei RegisterHotKey
                if (key == Key.Tab && (mods & 11) == 0) return;  // weiter mit der Tastatur bedienbar
                if (!capture)
                {
                    if (mods == 0 && (key == Key.Enter || key == Key.Space)) { start(); e.Handled = true; }
                    return;
                }
                e.Handled = true;
                if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt || key == Key.LeftShift ||
                    key == Key.RightShift || key == Key.LWin || key == Key.RWin) return;
                if (key == Key.Escape && mods == 0) { Keyboard.ClearFocus(); return; }
                int vk = KeyInterop.VirtualKeyFromKey(key);
                string bad = Hotkeys.Problem(mods, vk) ??
                    (cfg.Hotkeys.Any(o => o != k && o.Vk == vk && o.Mods == mods) ? L.T("Dieses Kürzel hast du schon vergeben") : null);
                if (bad != null) { say(bad); return; }
                k.Mods = mods;
                k.Vk = vk;
                say("");
                Later();
                Keyboard.ClearFocus();
            };
            d.Children.Add(box);

            AddRight(d, "✕", L.T("Kürzel entfernen"), true, delegate { cfg.Hotkeys.Remove(k); BuildKeys(); Later(); });
            Button target = Choose(L.T("Was soll geschaltet werden?"), k.Entity, Switchable, (id, n) => { k.Entity = id; k.Name = n; });
            target.Margin = new Thickness(8, 0, 4, 0);
            AutomationProperties.SetName(target, L.T("Entität wählen"));
            target.Visibility = k.Action == "entity" ? Visibility.Visible : Visibility.Hidden;
            ComboBox act = Pick(KeyActions, k.Action, v =>
            {
                k.Action = v;
                target.Visibility = v == "entity" ? Visibility.Visible : Visibility.Hidden;
            });
            act.Width = 200;
            act.Margin = new Thickness(8, 0, 0, 0);
            AutomationProperties.SetName(act, L.T("Aktion"));
            d.Children.Add(act);
            d.Children.Add(target);
            var p = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            p.Children.Add(d);
            p.Children.Add(note);
            return p;
        }

        static Button AddRight(DockPanel d, string text, string tip, bool enabled, Action a)
        {
            var b = new Button { Content = text, ToolTip = tip, IsEnabled = enabled, Width = 30 };
            b.SetResourceReference(StyleProperty, "Quiet");
            AutomationProperties.SetName(b, tip);
            b.Click += delegate { a(); };
            DockPanel.SetDock(b, Dock.Right);
            d.Children.Add(b);
            return b;
        }

        // Griff zum Verschieben: gedrueckt halten und ziehen, oder mit Pfeil hoch/runter
        void Grip(DockPanel d, StackPanel box, Item i)
        {
            TextBlock glyph = App.IconText("\uE76F", 16, "Fg");  // GripperBarHorizontal
            var grip = new Button { Width = 34, Cursor = Cursors.SizeNS, ToolTip = L.T("Ziehen zum Verschieben"), Content = glyph };
            grip.SetResourceReference(StyleProperty, "Quiet");
            AutomationProperties.SetName(grip, L.T("{0} verschieben", i.Name));
            DockPanel.SetDock(grip, Dock.Right);
            d.Children.Add(grip);

            bool dragging = false;
            ScrollViewer view = null;
            var roll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            Action follow = delegate
            {
                if (view != null)
                {
                    double y = Mouse.GetPosition(view).Y;  // am Rand weiterrollen, auch ohne Mausbewegung
                    if (y < 30) view.ScrollToVerticalOffset(view.VerticalOffset - 14);
                    else if (y > view.ActualHeight - 30) view.ScrollToVerticalOffset(view.VerticalOffset + 14);
                }
                double at = Mouse.GetPosition(items).Y;
                int target = 0;
                foreach (UIElement e in items.Children)
                {
                    var f = e as FrameworkElement;
                    if (e == box || f == null) continue;
                    if (at > f.TranslatePoint(new Point(0, 0), items).Y + f.ActualHeight / 2) target++;
                }
                Shift(box, target);
            };
            roll.Tick += delegate { follow(); };
            grip.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)  // vor dem Knopf selbst, der sonst die Maus faengt
            {
                grip.Focus();
                if (!grip.CaptureMouse()) return;
                dragging = true;
                e.Handled = true;
                for (DependencyObject o = items; o != null && view == null; o = System.Windows.Media.VisualTreeHelper.GetParent(o)) view = o as ScrollViewer;
                box.SetResourceReference(Panel.BackgroundProperty, "Hover");
                roll.Start();
            };
            grip.PreviewMouseMove += delegate { if (dragging) follow(); };
            grip.PreviewMouseLeftButtonUp += delegate { if (dragging) grip.ReleaseMouseCapture(); };
            grip.LostMouseCapture += delegate
            {
                if (!dragging) return;
                dragging = false;
                roll.Stop();
                box.Background = null;
                Later();
            };
            grip.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key != Key.Up && e.Key != Key.Down) return;
                e.Handled = true;
                Shift(box, items.Children.IndexOf(box) + (e.Key == Key.Up ? -1 : 1));
                box.BringIntoView();
                Later();
            };
        }

        // Tauscht die Nachbarn um die gezogene Zeile herum. Die Zeile selbst bleibt im Baum, sonst verloere der Griff die Maus.
        void Shift(StackPanel box, int target)
        {
            int at = items.Children.IndexOf(box);
            target = Math.Max(0, Math.Min(Math.Min(items.Children.Count, cfg.Items.Count) - 1, target));
            if (at < 0) return;
            while (at != target)
            {
                int next = at + Math.Sign(target - at);
                UIElement other = items.Children[next];
                items.Children.RemoveAt(next);
                items.Children.Insert(at, other);
                Item swap = cfg.Items[next];
                cfg.Items[next] = cfg.Items[at];
                cfg.Items[at] = swap;
                at = next;
            }
        }

        int asked;

        async void Ideas()
        {
            search.Clear();
            find.Stop();
            int mine = ++asked;
            results.Children.Clear();
            results.Children.Add(Wrap(L.T("Suche passende Geräte …")));
            string err = null;
            List<KeyValuePair<string, EntityState>> found = null;
            var rooms = new Dictionary<string, string>();
            try { rooms = await App.Me.Hub.Rooms(); }
            catch (Exception) { }  // geht auch ohne Raeume
            try { found = await App.Me.Hub.GetAll(); }
            catch (Exception e) { err = e.Message; }
            if (mine != asked) return;  // inzwischen sucht der Benutzer selbst
            results.Children.Clear();
            if (err != null) { results.Children.Add(Wrap(L.T("Suche nicht möglich: ") + err)); return; }
            results.Children.Add(new Suggest(cfg.Items.Count == 0, found, rooms, take =>
            {
                results.Children.Clear();
                if (take.Count == 0) return;
                cfg.Items.AddRange(take);
                foreach (Item i in take) cfg.PutInto(i, App.Me.Hub.Place(i.Entity));
                BuildGroups();
                BuildItems();
                Later();
            }));
        }

        async void Search()
        {
            string q = search.Text.Trim();
            asked++;
            results.Children.Clear();
            if (q.Length < 2) return;
            string err = null;
            int version = App.Me.Hub.Version;
            if (all == null || allOf != version)
            {
                try { all = await App.Me.Hub.GetAll(); allOf = version; }
                catch (Exception e) { err = e.Message; }
                if (q != search.Text.Trim()) return;  // inzwischen weitergetippt: der neue Durchlauf zeigt die Treffer
                results.Children.Clear();
            }
            if (err != null) { results.Children.Add(Wrap(L.T("Suche nicht möglich: ") + err)); return; }
            // Schon vorhandene bleiben waehlbar: dieselbe Entitaet kann mehrere Attribute zeigen
            var hits = EntityDialog.Search(all, q).OrderBy(k => k.Value.State == "unavailable" || k.Value.State == "unknown").ThenBy(k => k.Key).ToList();
            if (hits.Count == 0) results.Children.Add(Wrap(L.T("Keine passende Entität gefunden.")));
            foreach (var h in hits.Take(20)) results.Children.Add(Hit(h.Key, h.Value));
            if (hits.Count > 20) results.Children.Add(Wrap(L.T("{0} weitere Treffer. Suche genauer eingrenzen.", hits.Count - 20)));
            string missing = App.Me.Hub.All.Length > 1 ? App.Me.Hub.Trouble() : null;
            if (missing != null) results.Children.Add(Wrap(missing));
        }

        UIElement Hit(string id, EntityState s)
        {
            string name = EntityDialog.NameOf(id, s);
            TextBlock v = App.Text(Format.Value(new Item { Entity = id }, s), 13, "Fg");
            v.MaxWidth = 140;
            return EntityDialog.Hit(id, name, L.T("{0} hinzufügen", name), v, delegate
            {
                var i = new Item { Entity = id, Name = name };
                cfg.Items.Insert(0, i);
                if (App.Me.Hub.Place(id) != null)  // sonst saehe man nicht, dass es aus dem anderen System kommt
                {
                    cfg.PutInto(i, App.Me.Hub.Place(id));
                    BuildGroups();
                }
                search.Clear();  // der neue Wert steht jetzt direkt darunter, ganz oben in der Liste
                results.Children.Clear();
                BuildItems();
                Later();
            });
        }
    }
}
