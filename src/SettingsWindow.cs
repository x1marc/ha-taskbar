using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace HaTaskbar
{
    public class SettingsWindow : Window
    {
        static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
        static readonly string[][] Sizes = { new[] { "s", "Klein" }, new[] { "m", "Normal" }, new[] { "l", "Groß" } };
        static readonly string[][] Spacings = { new[] { "s", "Eng" }, new[] { "m", "Normal" }, new[] { "l", "Weit" } };
        static readonly string[][] Sides = { new[] { "left", "Links" }, new[] { "right", "Rechts" } };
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
        static readonly string[][] KeyActions = { new[] { "panel", "Aufklappfenster" }, new[] { "ha", "Home Assistant öffnen" }, new[] { "entity", "Schalten …" } };
        static readonly string[] Switchable = { "light", "switch", "input_boolean", "fan", "scene", "script", "button", "input_button" };
        static readonly string[] TriggerDomains = { "binary_sensor", "event", "input_boolean", "input_button", "button" };

        readonly Config cfg = App.Me.Cfg;
        readonly StackPanel keys = new StackPanel();
        readonly TextBlock pcNote = App.Text("", 13, "Dim");
        readonly TextBox url = new TextBox();
        readonly PasswordBox token = new PasswordBox();
        readonly TextBlock status = App.Text("", 13, "Dim");
        readonly Button login = new Button { Content = "Im Browser anmelden" };
        readonly Button logout = new Button { Content = "Abmelden" };
        readonly StackPanel items = new StackPanel();
        readonly HashSet<Item> open = new HashSet<Item>();
        readonly TextBox search = new TextBox();
        readonly StackPanel results = new StackPanel();
        readonly DispatcherTimer apply = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        readonly DispatcherTimer find = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        readonly TabControl tabs = new TabControl();
        readonly TextBlock backupNote = App.Text("", 13, "Dim");
        readonly Slider cameraSize = new Slider { Minimum = 240, Width = 190, SmallChange = 20, LargeChange = 80, IsMoveToPointEnabled = true };
        bool syncing;
        List<KeyValuePair<string, EntityState>> all;
        CancellationTokenSource loginCts;
        string lastStatus;

        public SettingsWindow()
        {
            Title = "HA Taskleiste – Einstellungen";
            Width = 800; Height = Math.Min(760, SystemParameters.WorkArea.Height); MinWidth = 720; MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = App.Ui; FontSize = 14;
            UseLayoutRounding = true;
            SetResourceReference(BackgroundProperty, "Bg");
            SetResourceReference(ForegroundProperty, "Fg");
            SourceInitialized += delegate { App.DarkTitle(this); };

            tabs.Items.Add(Tab("Werte", Values()));
            tabs.Items.Add(Tab("Taskleiste", Look()));
            tabs.Items.Add(Tab("Aufklappfenster", PanelTab()));
            tabs.Items.Add(Tab("Tasten", KeyTab()));
            tabs.Items.Add(Tab("PC", PcTab()));
            tabs.Items.Add(Tab("Verhalten", Behaviour()));
            tabs.Items.Add(Tab("Sicherung", Backup()));
            tabs.Items.Add(Tab("Verbindung", Connection()));
            tabs.SelectedIndex = App.Me.Client.Status == Link.NoLogin ? tabs.Items.Count - 1 : 0;
            Content = tabs;

            search.TextChanged += delegate { find.Stop(); find.Start(); };
            find.Tick += delegate { find.Stop(); Search(); };
            apply.Tick += delegate { apply.Stop(); App.Me.ItemsChanged(); };
            Action changed = delegate { Dispatcher.BeginInvoke(new Action(ShowStatus)); };
            App.Me.Client.Changed += changed;
            App.Me.Pc.Changed += ShowPc;
            App.Me.Notifier.CameraChanged += SyncCamera;
            Closed += delegate
            {
                App.Me.Client.Changed -= changed;
                App.Me.Pc.Changed -= ShowPc;
                App.Me.Notifier.CameraChanged -= SyncCamera;
                App.Me.Keys.Apply(cfg.Hotkeys);
                find.Stop();
                if (loginCts != null) loginCts.Cancel();
                if (apply.IsEnabled) { apply.Stop(); App.Me.ItemsChanged(); }
            };
            BuildItems();
            BuildKeys();
            ShowPc();
            ShowStatus();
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
            p.Children.Add(Labeled("Hinzufügen", search));
            search.ToolTip = "Name oder Entitäts-ID eingeben";
            AutomationProperties.SetName(search, "Entität suchen und hinzufügen");
            p.Children.Add(results);
            p.Children.Add(Wrap("Der Schalter zeigt den Wert in der Taskleiste. Was oben steht, hat bei wenig Platz Vorrang. „Mehr“ öffnet Symbol, Farbe, Warnung und weitere Optionen."));
            p.Children.Add(items);
            return p;
        }

        StackPanel Look()
        {
            var p = new StackPanel();
            p.Children.Add(Setting("Position", "Freie Stelle der Taskleiste, die benutzt wird", Pick(Sides, cfg.Side, v => cfg.Side = v)));
            p.Children.Add(Setting("Schriftgröße", null, Pick(Sizes, cfg.Size, v => cfg.Size = v)));
            p.Children.Add(Setting("Abstand", "Platz zwischen den Werten", Pick(Spacings, cfg.Spacing, v => cfg.Spacing = v)));
            p.Children.Add(Setting("Namen anzeigen", "Ausgeschaltet steht nur der Wert da, so passt mehr in die Leiste", Switch(!cfg.HideLabels, v => cfg.HideLabels = !v)));
            p.Children.Add(Setting("Trennlinien", "Dünne Linie zwischen den Werten", Switch(cfg.Separators, v => cfg.Separators = v)));
            p.Children.Add(Setting("Hintergrund", "Leicht abgesetzte Fläche hinter den Werten", Switch(cfg.Backdrop, v => cfg.Backdrop = v)));
            p.Children.Add(Setting("Wechsel", "Takt für Werte mit „Im Wechsel zeigen“ (Werte → Mehr)", PickInt(Turns, cfg.RotateSeconds, v => cfg.RotateSeconds = v)));
            return p;
        }

        StackPanel PanelTab()
        {
            var p = new StackPanel();
            p.Children.Add(Setting("Breite", null, Pick(Widths, cfg.PanelWidth, v => cfg.PanelWidth = v)));
            p.Children.Add(Setting("Verlaufskurven", "Zeitraum der Kurven neben Messwerten", PickInt(Spans, cfg.ChartHours, v => cfg.Chart = v)));
            p.Children.Add(Setting("Große Kurve", "Erscheint beim Drüberfahren. Auf der kleinen Kurve zeigt die Maus Wert und Uhrzeit jeder Stelle.", Pick(BigCharts, cfg.BigChart, v => cfg.BigChart = v)));
            p.Children.Add(Setting("Große Kurve öffnen nach", "So lange muss die Maus auf dem Messwert stehen", PickInt(Delays, cfg.ChartDelay.Value, v => cfg.ChartDelay = v)));
            p.Children.Add(Setting("Farbe der Kurven", "Gilt für alle Werte ohne eigene Farbe. Einzeln einstellbar unter Werte → Mehr.", new ColorChoice(cfg.ChartColor, "Standard", () => "Accent", v => { cfg.ChartColor = v; Later(); })));

            Slider size = cameraSize;
            size.Maximum = Math.Max(600, Math.Min(1600, SystemParameters.WorkArea.Width - 40));
            size.Value = cfg.CameraWidth;
            AutomationProperties.SetName(size, "Größe des Kamerabilds");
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
            var preview = new Button { Content = "Vorschau", Margin = new Thickness(12, 0, 0, 0) };
            preview.Click += delegate
            {
                Item cam = cfg.Items.FirstOrDefault(IsCamera);
                if (cam == null) App.Me.Notifier.Show("Keine Kamera", "Füge zuerst unter Werte eine Kamera hinzu.");
                else App.Me.Notifier.TogglePinned(cam);
            };
            var s = new StackPanel { Orientation = Orientation.Horizontal };
            s.Children.Add(size);
            s.Children.Add(px);
            s.Children.Add(preview);
            p.Children.Add(Setting("Größe des Kamerabilds", "Breite beim Drüberfahren und beim Einblenden", s));
            var home = new Button { Content = "Zurücksetzen" };
            home.Click += delegate { cfg.CameraX = cfg.CameraY = null; App.Me.Notifier.UpdateCamera(); Later(); };
            p.Children.Add(Setting("Platz des Kamerabilds", "Öffne die Vorschau und zieh das Bild an die gewünschte Stelle. Am Rand ziehen ändert die Größe. Zurücksetzen stellt es wieder unten rechts hin.", home));
            p.Children.Add(Setting("Kamerabild erneuern", "Live zeigt echtes Video ohne Ton. Bis es startet und bei Kameras ohne Video siehst du einzelne Bilder.",
                PickInt(Refreshes, cfg.CameraLive ? 0 : cfg.CameraRefresh, v => { cfg.CameraLive = v == 0; if (v > 0) cfg.CameraRefresh = v; })));
            p.Children.Add(Setting("Einblenden für", "Dauer, wenn Klingel oder Bewegung das Bild auslöst. Den Auslöser wählst du unter Werte → Mehr bei der Kamera.", PickInt(Durations, cfg.CameraSeconds, v => cfg.CameraSeconds = v)));
            return p;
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
            var save = new Button { Content = "Speichern …" };
            save.Click += delegate { SaveBackup(); };
            p.Children.Add(Setting("Einstellungen sichern", "Alle Werte, Farben, Tasten und Ansichten in einer Datei. Zugangsdaten sind nicht enthalten.", save));
            var load = new Button { Content = "Datei wählen …" };
            load.Click += delegate { LoadBackup(); };
            p.Children.Add(Setting("Einstellungen wiederherstellen", "Ersetzt die jetzigen Einstellungen. Die Anmeldung und die Meldung dieses PCs bleiben, wie sie sind.", load));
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
                Title = "Einstellungen sichern", Filter = "Sicherung (*.json)|*.json", DefaultExt = ".json",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                FileName = "HA Taskleiste " + DateTime.Now.ToString("yyyy-MM-dd") + ".json"
            };
            if (d.ShowDialog(this) != true) return;
            // Nicht die laufende Konfiguration ueberschreiben, darin steht die Anmeldung
            if (string.Equals(System.IO.Path.GetFullPath(d.FileName), System.IO.Path.GetFullPath(cfg.FilePath), StringComparison.OrdinalIgnoreCase))
            {
                backupNote.Text = "Nicht gesichert: Diese Datei benutzt die App selbst. Bitte einen anderen Namen wählen.";
                return;
            }
            try { cfg.Export(d.FileName); backupNote.Text = "Gesichert: " + d.FileName; }
            catch (Exception e) { backupNote.Text = "Nicht gesichert: " + e.Message; }
        }

        void LoadBackup()
        {
            var d = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Einstellungen wiederherstellen", Filter = "Sicherung (*.json)|*.json",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            };
            if (d.ShowDialog(this) != true) return;
            string undo = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(cfg.FilePath), "vor-wiederherstellung.json");
            try
            {
                Config c = Config.ReadBackup(d.FileName);
                if (MessageBox.Show(this, "Die Sicherung enthält " + c.Items.Count + " Werte und " + c.Hotkeys.Count + " Tastenkürzel.\n\nJetzige Einstellungen ersetzen?",
                    "Wiederherstellen", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
                apply.Stop();
                // Wer gerade den letzten Rueckweg einspielt, behaelt die Datei, bis sie gelesen ist (oben schon geschehen)
                cfg.Export(undo);
                cfg.Restore(c);
            }
            catch (Exception e) { backupNote.Text = "Nicht wiederhergestellt: " + e.Message; return; }
            App.Me.Reload("Wiederhergestellt. Der Stand davor liegt in " + undo);
        }

        StackPanel KeyTab()
        {
            var p = new StackPanel();
            p.Children.Add(Wrap("Kürzel gelten überall in Windows. Klicke in das Feld und drücke die gewünschte Kombination."));
            p.Children.Add(keys);
            var add = new Button { Content = "Kürzel hinzufügen", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            add.Click += delegate { cfg.Hotkeys.Add(new Hotkey { Action = "entity" }); BuildKeys(); Later(); };
            p.Children.Add(add);
            return p;
        }

        StackPanel PcTab()
        {
            var p = new StackPanel();
            p.Children.Add(Setting("Diesen PC an Home Assistant melden",
                "Legt dort das Gerät „" + Environment.MachineName + "“ an, mit Aktiv, Gesperrt, Akku, Lädt und dem, was du unten wählst. Eingaben werden nie übertragen.",
                Switch(cfg.PcEnabled, v => { cfg.PcEnabled = v; App.Me.Pc.Reset(); ShowPc(); })));
            pcNote.TextWrapping = TextWrapping.Wrap;
            pcNote.Margin = new Thickness(0, 12, 0, 8);
            p.Children.Add(pcNote);
            p.Children.Add(Setting("Nachrichten anzeigen",
                "Home Assistant schickt sie mit der Aktion notify.mobile_app_" + System.Text.RegularExpressions.Regex.Replace(Environment.MachineName.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_') + ". Der PC muss dafür an sein.",
                Switch(!cfg.PcNoMessages, v => { cfg.PcNoMessages = !v; App.Me.Pc.Refresh(); })));
            p.Children.Add(Setting("Ton bei Nachrichten", null, Switch(!cfg.PcSilent, v => cfg.PcSilent = !v)));
            p.Children.Add(Setting("Befehle erlauben", "Automationen dürfen den PC sperren, in den Energiesparmodus schicken, den Bildschirm ausschalten sowie Ton und Medien steuern.",
                Switch(cfg.PcCommands, v => { cfg.PcCommands = v; App.Me.Pc.Refresh(); })));
            p.Children.Add(Setting("Inaktiv nach", "So lange ohne Maus und Tastatur gilt der PC noch als benutzt", PickInt(Idles, cfg.PcIdleMinutes, v => cfg.PcIdleMinutes = v)));
            p.Children.Add(Setting("Messwerte senden", "Auslastung, Netzwerk, Speicherplatz und Windows. Alles andere wird sofort gemeldet.", PickInt(Intervals, cfg.PcSeconds, v => { cfg.PcSeconds = v; App.Me.Pc.Refresh(); })));
            foreach (string[] g in PcSensors.Groups)
            {
                string key = g[0];
                p.Children.Add(Setting(g[1], g[2], Switch(cfg.PcGroups.Contains(key), v =>
                {
                    cfg.PcGroups.Remove(key);
                    if (v) cfg.PcGroups.Add(key);
                    App.Me.Pc.Refresh();
                })));
            }
            return p;
        }

        void ShowPc()
        {
            pcNote.Text = App.Me.Pc.Message != "" ? App.Me.Pc.Message
                : cfg.PcEnabled ? "Wird angemeldet …"
                : cfg.PcHook != null ? "Ausgeschaltet. Das Gerät bleibt in Home Assistant, bis du es dort unter „Mobile App“ löschst." : "";
        }

        StackPanel Behaviour()
        {
            var p = new StackPanel();
            p.Children.Add(Setting("Mit Windows starten", null, Switch(App.Autostart, v => App.Autostart = v)));
            p.Children.Add(Setting("Klick öffnet", "Das andere erreichst du per Rechtsklick", Pick(Clicks, cfg.Click, v => cfg.Click = v)));
            var path = Input(cfg.StartPath, 220, v => cfg.StartPath = v);
            path.ToolTip = "Leer lassen für die Startseite";
            p.Children.Add(Setting("Seite in Home Assistant", "Dashboard, das sich im Browser öffnet, z. B. /lovelace/0", path));
            p.Children.Add(Setting("Bei Vollbild ausblenden", "Für Spiele und Videos", Switch(!cfg.KeepFullscreen, v => cfg.KeepFullscreen = !v)));
            p.Children.Add(Setting("Warnfarbe", "Für Werte, die warnen, und für Hinweise. Einzeln einstellbar unter Werte → Mehr.", new ColorChoice(cfg.WarnColor, "Standard", () => "Warn", v => { cfg.WarnColor = v; Later(); })));
            p.Children.Add(Setting("Alarmfarbe", "Für die zweite Stufe. Ab wann ein Wert Alarm gibt, stellst du unter Werte → Mehr ein.", new ColorChoice(cfg.AlarmColor, "Standard", () => "Alarm", v => { cfg.AlarmColor = v; Later(); })));
            var test = new Button { Content = "Testen" };
            test.Click += delegate { App.Me.Notifier.Show("HA Taskleiste", "So sieht ein Hinweis aus."); };
            p.Children.Add(Setting("Hinweise bei Warnung", "Je Wert einschaltbar unter Werte → Mehr. Höchstens alle 10 Minuten pro Wert, nicht bei Vollbild.", test));
            var alarm = new Button { Content = "Testen" };
            alarm.Click += delegate { App.Me.Notifier.ShowAlarm("HA Taskleiste", "Alarm: So sieht ein Alarm aus.", null); };
            p.Children.Add(Setting("Hinweise bei Alarm", "Erscheinen auch bei Vollbild. Höchstens alle 10 Minuten pro Wert.", alarm));
            p.Children.Add(Setting("Ton bei Alarm", null, Switch(!cfg.AlarmSilent, v => cfg.AlarmSilent = !v)));
            p.Children.Add(Setting("Alarm anzeigen für", null, PickInt(Stays, cfg.AlarmSeconds, v => cfg.AlarmSeconds = v)));
            p.Children.Add(Setting("Benachrichtigungen anzeigen für", "Gilt für Warnungen und Nachrichten aus Home Assistant. Mit der Maus darauf bleiben sie stehen.", PickInt(Stays, cfg.MessageSeconds.Value, v => cfg.MessageSeconds = v)));
            p.Children.Add(Setting("Mit Knöpfen anzeigen für", "Für Nachrichten, auf die du antworten kannst", PickInt(Stays, cfg.ButtonSeconds.Value, v => cfg.ButtonSeconds = v)));
            return p;
        }

        StackPanel Connection()
        {
            var p = new StackPanel();
            url.Text = cfg.Url;
            p.Children.Add(Labeled("Adresse", url));
            login.SetResourceReference(StyleProperty, "Primary");
            login.Click += delegate { DoLogin(); };
            logout.Margin = new Thickness(8, 0, 0, 0);
            logout.Click += delegate { DoLogout(); };
            status.TextWrapping = TextWrapping.Wrap;
            status.Margin = new Thickness(12, 0, 0, 0);
            var line = new DockPanel { Margin = new Thickness(100, 0, 0, 16) };
            line.Children.Add(login);
            line.Children.Add(logout);
            line.Children.Add(status);
            p.Children.Add(line);

            var use = new Button { Content = "Übernehmen", Margin = new Thickness(8, 0, 0, 0) };
            use.Click += delegate { UseToken(); };
            var tl = new DockPanel();
            DockPanel.SetDock(use, Dock.Right);
            tl.Children.Add(use);
            tl.Children.Add(token);
            p.Children.Add(Labeled("Oder Token", tl));
            AutomationProperties.SetName(token, "Langlebiges Zugriffstoken");
            return p;
        }

        // ---------- Bausteine ----------

        static TextBlock Wrap(string s)
        {
            TextBlock t = App.Text(s, 13, "Dim");
            t.TextWrapping = TextWrapping.Wrap;
            t.Margin = new Thickness(0, 4, 0, 12);
            return t;
        }

        static UIElement Labeled(string label, FrameworkElement e)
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
            t.ToolTip = "Für Werte ohne Zahl, z. B. Offen, An oder on";
            return t;
        }

        TextBox NumberInput(double? value, Action<double?> set)
        {
            var t = new TextBox { Text = value == null ? "" : value.Value.ToString(De), Width = 170 };
            t.TextChanged += delegate
            {
                double v;
                bool ok = double.TryParse(t.Text.Trim().Replace('.', ',').Replace('−', '-'), NumberStyles.Float, De, out v);
                bool bad = !ok && t.Text.Trim() != "";
                t.SetResourceReference(BorderBrushProperty, bad ? "Warn" : "Line");
                t.ToolTip = bad ? "Bitte eine Zahl eingeben" : null;
                set(ok ? v : (double?)null);
                Later();
            };
            return t;
        }

        ComboBox PickInt(string[][] options, int value, Action<int> set)
        {
            return Pick(options, value.ToString(), v => set(int.Parse(v)));
        }

        static bool IsCamera(Item i) { return i.Entity.StartsWith("camera.", StringComparison.Ordinal) || i.Entity.StartsWith("image.", StringComparison.Ordinal); }

        // Knopf, der die gewaehlte Entitaet zeigt und die Auswahl oeffnet
        Button Choose(string title, string current, string[] domains, Action<string, string> set)
        {
            var b = new Button { Content = App.Text(current ?? "Wählen …", 13, "Fg"), ToolTip = current };
            b.Click += delegate
            {
                var d = new EntityDialog(this, title, domains);
                if (d.ShowDialog() != true) return;
                b.Content = App.Text(d.Entity, 13, "Fg");
                b.ToolTip = d.Entity;
                set(d.Entity, d.EntityName);
                Later();
            };
            return b;
        }

        // options: je { Wert, Beschriftung, ... }
        ComboBox Pick(string[][] options, string value, Action<string> set)
        {
            var c = new ComboBox { Width = 220 };
            foreach (string[] o in options) c.Items.Add(o[1]);
            c.SelectedIndex = Math.Max(0, Array.FindIndex(options, o => o[0] == (value ?? "")));
            c.SelectionChanged += delegate { set(options[c.SelectedIndex][0]); Later(); };
            // Mausrad soll die Seite scrollen, nicht unbemerkt die Auswahl aendern
            c.PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                if (c.IsDropDownOpen) return;
                e.Handled = true;
                var up = c.Parent as UIElement;
                if (up != null) up.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
            };
            return c;
        }

        // ---------- Werte ----------

        void BuildItems()
        {
            items.Children.Clear();
            if (cfg.Items.Count == 0) items.Children.Add(Wrap("Noch keine Werte. Suche oben nach einer Entität und füge sie hinzu."));
            for (int n = 0; n < cfg.Items.Count; n++) items.Children.Add(ItemRow(cfg.Items[n], n));
        }

        UIElement ItemRow(Item i, int n)
        {
            var d = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            CheckBox bar = Switch(i.Bar, v => i.Bar = v);
            bar.Margin = new Thickness(0, 0, 10, 0);
            bar.ToolTip = "In der Taskleiste zeigen";
            AutomationProperties.SetName(bar, i.Name + " in der Taskleiste zeigen");
            d.Children.Add(bar);
            TextBlock icon = App.IconText(Format.Glyph(i), 16, "Fg");
            icon.TextAlignment = TextAlignment.Center;
            d.Children.Add(new Border { Width = 26, Margin = new Thickness(0, 0, 4, 0), Child = icon });
            var name = new TextBox { Text = i.Name, Width = 170 };
            AutomationProperties.SetName(name, "Name für " + i.Entity);
            name.TextChanged += delegate { i.Name = name.Text; Later(); };
            d.Children.Add(name);

            var box = new StackPanel();
            AddRight(d, "✕", "Entfernen", true, delegate { cfg.Items.Remove(i); open.Remove(i); BuildItems(); Later(); });
            AddRight(d, "↓", "Nach unten", n < cfg.Items.Count - 1, delegate { MoveItem(n, n + 1); });
            AddRight(d, "↑", "Nach oben", n > 0, delegate { MoveItem(n, n - 1); });
            Button more = null;
            more = AddRight(d, open.Contains(i) ? "Weniger" : "Mehr", "Weitere Optionen für " + i.Name, true, delegate
            {
                if (open.Remove(i)) box.Children.RemoveAt(1);
                else { open.Add(i); box.Children.Add(Details(i, icon)); }
                more.Content = open.Contains(i) ? "Weniger" : "Mehr";
            });
            more.Width = 76;
            TextBlock id = App.Text(i.Entity, 12, "Dim");
            id.Margin = new Thickness(10, 0, 10, 0);
            id.ToolTip = i.Entity;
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

            Field(g, "Symbol", Pick(Format.Icons, i.Icon, v =>
            {
                i.Icon = v;
                icon.Text = Format.Glyph(i);
                icon.Visibility = icon.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            }));
            if (IsCamera(i))
            {
                Field(g, "Im Aufklappfenster", Switch(!i.HidePanel, v => i.HidePanel = !v));
                Field(g, "Einblenden bei", Choose("Auslöser für das Kamerabild", i.Trigger, TriggerDomains, (id, n) => { i.Trigger = id; }));
                var none = new Button { Content = "Kein Auslöser" };
                none.Click += delegate { i.Trigger = null; BuildItems(); Later(); };
                Field(g, "", none);
                return Frame(g);
            }
            Field(g, "Farbe", Pick(Format.Colors, i.Color, v => i.Color = v));
            Field(g, "Anzeigen", Pick(Attributes(i), i.Attribute, v => i.Attribute = v == "" ? null : v));
            Field(g, "Nachkommastellen", Pick(Digits, i.Decimals == null ? "" : i.Decimals.ToString(), v => i.Decimals = v == "" ? (int?)null : int.Parse(v)));
            TextBox unit = Input(i.Unit, 170, v => i.Unit = v);
            unit.ToolTip = "Leer lassen für die Einheit aus Home Assistant";
            Field(g, "Eigene Einheit", unit);
            Field(g, "Einheit anzeigen", Switch(!i.HideUnit, v => i.HideUnit = !v));
            Field(g, "Warnen ab", NumberInput(i.WarnAbove, v => i.WarnAbove = v));
            Field(g, "Warnen bis", NumberInput(i.WarnBelow, v => i.WarnBelow = v));
            Field(g, "Warnen bei Text", StateInput(i.WarnState, v => i.WarnState = v));
            Field(g, "Warnfarbe", new ColorChoice(i.WarnColor, "Wie eingestellt", () => Format.LevelColor(null, 1), v => { i.WarnColor = v; Later(); }));
            Field(g, "Alarm ab", NumberInput(i.AlarmAbove, v => i.AlarmAbove = v));
            Field(g, "Alarm bis", NumberInput(i.AlarmBelow, v => i.AlarmBelow = v));
            Field(g, "Alarm bei Text", StateInput(i.AlarmState, v => i.AlarmState = v));
            Field(g, "Alarmfarbe", new ColorChoice(i.AlarmColor, "Wie eingestellt", () => Format.LevelColor(null, 2), v => { i.AlarmColor = v; Later(); }));
            Field(g, "Hinweis bei Warnung", Switch(i.Notify, v => i.Notify = v));
            Field(g, "Hinweis bei Alarm", Switch(!i.AlarmQuiet, v => i.AlarmQuiet = !v));
            Field(g, "Leiste: nur bei Warnung oder Alarm", Switch(i.OnlyWarn, v => i.OnlyWarn = v));
            Field(g, "Im Aufklappfenster", Switch(!i.HidePanel, v => i.HidePanel = !v));
            Field(g, "Im Wechsel zeigen", Switch(i.Rotate, v => i.Rotate = v));
            Field(g, "Verlaufskurve", Switch(!i.HideChart, v => i.HideChart = !v));
            Field(g, "Kurvenfarbe", new ColorChoice(i.ChartColor, "Wie eingestellt", () => ColorChoice.Valid(i.Color) ? i.Color : ColorChoice.Valid(cfg.ChartColor) ? cfg.ChartColor : "Accent", v => { i.ChartColor = v; Later(); }));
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
            EntityState s;
            if (App.Me.Client.States.TryGetValue(i.Entity, out s))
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
            say(App.Me.Keys.Taken.Contains(k) ? "Dieses Kürzel benutzt schon ein anderes Programm" : "");

            var d = new DockPanel();
            var box = new TextBox { Text = Hotkeys.Text(k), Width = 190, IsReadOnly = true, IsReadOnlyCaretVisible = false };
            AutomationProperties.SetName(box, "Tastenkürzel");
            // Aufnahme erst auf Klick oder Enter: beim Reiterwechsel bekommt das erste Feld von selbst den Fokus
            bool capture = false;
            Action start = delegate { capture = true; App.Me.Keys.Clear(); box.Text = "Kombination drücken …"; };
            // Verzoegert: aendert sich der Text schon beim Loslassen, gibt das Textfeld die Maus nicht mehr frei
            box.PreviewMouseLeftButtonUp += delegate { Dispatcher.BeginInvoke(new Action(delegate { if (!capture && box.IsKeyboardFocused) start(); })); };
            box.LostKeyboardFocus += delegate
            {
                if (!capture) return;
                capture = false;
                box.Text = Hotkeys.Text(k);
                App.Me.Keys.Apply(cfg.Hotkeys);
                if (App.Me.Keys.Taken.Contains(k)) say("Dieses Kürzel benutzt schon ein anderes Programm");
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
                    (cfg.Hotkeys.Any(o => o != k && o.Vk == vk && o.Mods == mods) ? "Dieses Kürzel hast du schon vergeben" : null);
                if (bad != null) { say(bad); return; }
                k.Mods = mods;
                k.Vk = vk;
                say("");
                Later();
                Keyboard.ClearFocus();
            };
            d.Children.Add(box);

            AddRight(d, "✕", "Kürzel entfernen", true, delegate { cfg.Hotkeys.Remove(k); BuildKeys(); Later(); });
            Button target = Choose("Was soll geschaltet werden?", k.Entity, Switchable, (id, n) => { k.Entity = id; k.Name = n; });
            target.Margin = new Thickness(8, 0, 4, 0);
            AutomationProperties.SetName(target, "Entität wählen");
            target.Visibility = k.Action == "entity" ? Visibility.Visible : Visibility.Hidden;
            ComboBox act = Pick(KeyActions, k.Action, v =>
            {
                k.Action = v;
                target.Visibility = v == "entity" ? Visibility.Visible : Visibility.Hidden;
            });
            act.Width = 200;
            act.Margin = new Thickness(8, 0, 0, 0);
            AutomationProperties.SetName(act, "Aktion");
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

        void MoveItem(int from, int to)
        {
            Item i = cfg.Items[from];
            cfg.Items.RemoveAt(from);
            cfg.Items.Insert(to, i);
            BuildItems();
            Later();
        }

        async void Search()
        {
            string q = search.Text.Trim();
            results.Children.Clear();
            if (q.Length < 2) return;
            string err = null;
            if (all == null)
            {
                try { all = await App.Me.Client.GetAll(); }
                catch (Exception e) { err = e.Message; }
                if (q != search.Text.Trim()) return;  // inzwischen weitergetippt: der neue Durchlauf zeigt die Treffer
                results.Children.Clear();
            }
            if (err != null) { results.Children.Add(Wrap("Suche nicht möglich: " + err)); return; }
            string[] words = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            // Schon vorhandene bleiben waehlbar: dieselbe Entitaet kann mehrere Attribute zeigen
            var hits = all.Where(k => words.All(w =>
                    k.Key.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (k.Value.A("friendly_name") ?? "").IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0))
                .OrderBy(k => k.Value.State == "unavailable" || k.Value.State == "unknown").ThenBy(k => k.Key).ToList();
            if (hits.Count == 0) results.Children.Add(Wrap("Keine passende Entität gefunden."));
            foreach (var h in hits.Take(20)) results.Children.Add(Hit(h.Key, h.Value));
            if (hits.Count > 20) results.Children.Add(Wrap((hits.Count - 20) + " weitere Treffer. Suche genauer eingrenzen."));
        }

        UIElement Hit(string id, EntityState s)
        {
            string name = s.A("friendly_name") ?? id;
            var d = new DockPanel();
            TextBlock v = App.Text(Format.Value(new Item { Entity = id }, s), 13, "Fg");
            v.MaxWidth = 140;
            DockPanel.SetDock(v, Dock.Right);
            d.Children.Add(v);
            var t = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            t.Children.Add(App.Text(name, 14, "Fg"));
            t.Children.Add(App.Text(id, 12, "Dim"));
            d.Children.Add(t);
            var b = new Button { Content = d, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            b.SetResourceReference(StyleProperty, "Quiet");
            AutomationProperties.SetName(b, name + " hinzufügen");
            b.Click += delegate
            {
                cfg.Items.Insert(0, new Item { Entity = id, Name = name });
                search.Clear();  // der neue Wert steht jetzt direkt darunter, ganz oben in der Liste
                results.Children.Clear();
                BuildItems();
                Later();
            };
            return b;
        }

        // ---------- Verbindung ----------

        void ShowStatus()
        {
            if (loginCts != null) return;
            var c = App.Me.Client;
            logout.Visibility = cfg.Secret == null ? Visibility.Collapsed : Visibility.Visible;
            string s = c.Status == Link.Online ? "Verbunden"
                : c.Status == Link.Connecting ? "Verbinde …"
                : c.Status == Link.Offline ? "Nicht erreichbar: " + c.Error
                : c.Error ?? "Noch nicht angemeldet";
            if (s == lastStatus) return;  // laufende Messwerte sollen Hinweise nicht ueberschreiben
            status.Text = lastStatus = s;
        }

        bool TakeUrl(out string u)
        {
            u = Config.NormalizeUrl(url.Text);
            if (u == null) { status.Text = "Diese Adresse ist ungültig. Beispiel: http://homeassistant.local:8123"; return false; }
            url.Text = u;
            return true;
        }

        // Adresse und Zugangsdaten werden nur gemeinsam gespeichert: ein Token geht nie an eine andere Adresse.
        void SaveLogin(string u, string secret)
        {
            if (cfg.Url != u || secret == null) cfg.PcEnabled = false;  // nicht ungefragt beim naechsten Server anmelden
            if (cfg.Url != u) { cfg.PcHook = null; cfg.PcKnown.Clear(); cfg.PcPush = false; }
            cfg.Url = u;
            cfg.SetSecret(secret);
            App.Me.Pc.Reset();
            History.Clear();
            all = null;
            lastStatus = null;
            App.Me.Connect();
            apply.Stop();
            App.Me.ItemsChanged();
        }

        async void DoLogin()
        {
            if (loginCts != null) { loginCts.Cancel(); return; }
            string u;
            if (!TakeUrl(out u)) return;
            loginCts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            login.Content = "Abbrechen";
            status.Text = "Warte auf die Anmeldung im Browser …";
            string err = null, secret = null;
            try { secret = await Login.Run(u, loginCts.Token); }
            catch (OperationCanceledException) { err = "Anmeldung abgebrochen"; }
            catch (Exception e) { err = "Anmeldung fehlgeschlagen: " + e.GetBaseException().Message; }
            loginCts = null;
            login.Content = "Im Browser anmelden";
            if (secret == null) { status.Text = err; return; }
            SaveLogin(u, secret);
            if (IsLoaded) Activate();
        }

        async void DoLogout()
        {
            string old = cfg.GetSecret(), u = cfg.Url, note = "Abgemeldet";
            SaveLogin(u, null);
            // Selbst eingefuegte Token gehoeren dem Benutzer und bleiben in Home Assistant bestehen
            if (old != null && old.StartsWith("refresh:", StringComparison.Ordinal))
            {
                try { await HaClient.Revoke(u, old.Substring(8)); }
                catch (Exception) { note = "Hier abgemeldet. Home Assistant war nicht erreichbar, der Zugang steht dort noch im Profil unter Sicherheit."; }
            }
            if (cfg.Secret == null) status.Text = note;
        }

        void UseToken()
        {
            string u, t = token.Password.Trim();
            if (t == "") { status.Text = "Bitte zuerst ein Token einfügen."; return; }
            if (!TakeUrl(out u)) return;
            token.Clear();
            SaveLogin(u, "token:" + t);
        }
    }
}
