using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

[assembly: AssemblyTitle("HA Taskleiste")]
[assembly: AssemblyVersion("1.15.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace HaTaskbar
{
    public class App : Application
    {
        public Config Cfg;
        public Hub Hub;
        public HaClient Client { get { return Hub.Main; } }  // das erste System, auch fuer den PC als Geraet
        public static App Me { get { return (App)Current; } }
        BarWindow bar;
        public Hotkeys Keys { get { return bar.Keys; } }
        public PcStatus Pc;
        public readonly Updates Updates = new Updates();
        SettingsWindow settings;
        bool? light;
        public readonly Notifier Notifier = new Notifier();

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "HATaskleiste";

        [STAThread]
        public static void Main(string[] args)
        {
            bool first;
            using (var mutex = new Mutex(true, @"Local\HaTaskleiste", out first))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\HaTaskleisteShow"))
            {
                if (!first)  // zweiter Start oeffnet die Einstellungen der laufenden App
                {
                    Native.AllowSetForegroundWindow(-1);  // sonst blinkt deren Fenster nur
                    show.Set();
                    return;
                }
                string path = args.Length == 2 && args[0] == "--config" ? Path.GetFullPath(args[1])
                    : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
                var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                try { app.Cfg = Config.Load(path); }
                catch (Exception e)
                {
                    MessageBox.Show(L.T("Die Datei {0} ist nicht lesbar:\n\n{1}", path, e.Message), "HA Taskleiste");
                    return;
                }
                L.Use(app.Cfg.Language);
                app.Hub = new Hub(app.Cfg);
                app.Startup += delegate
                {
                    app.CheckTheme();
                    app.bar = new BarWindow();
                    app.bar.Show();
                    app.Hub.Changed += delegate
                    {
                        app.Dispatcher.BeginInvoke(new Action(delegate { app.Notifier.Check(app.Cfg, app.Hub); }));
                    };
                    app.Connect();
                    app.Pc = new PcStatus(app.Cfg, app.Client);
                    app.Updates.Start();
                    if (app.Cfg.Homes.All(h => h.GetSecret() == null)) app.OpenSettings();
                    ThreadPool.RegisterWaitForSingleObject(show,
                        delegate { app.Dispatcher.BeginInvoke(new Action(app.OpenSettings)); }, null, -1, false);
                };
                app.Run();
                if (app.Pc != null) app.Pc.Stop();
                app.Hub.Stop();
                app.Cfg.LastChance();
            }
        }

        // Folgt dem hellen/dunklen Windows-Design
        public void CheckTheme()
        {
            object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0);
            bool l = v is int && (int)v == 1;
            if (light == l) return;
            light = l;
            string x;
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("theme.xaml"))) x = r.ReadToEnd();
            string[] c = l
                ? new[] { "#F3F3F3", "#FFFFFF", "#14000000", "#22000000", "#1A1A1A", "#5F5F5F", "#005FB8", "#FFFFFF", "#9D5D00", "#005FB8", "#0F7B0F", "#7A5C00", "#C42B1C", "#6B3FA0", "#C42B1C" }
                : new[] { "#202020", "#2D2D2D", "#18FFFFFF", "#22FFFFFF", "#FFFFFF", "#C0C0C0", "#4CC2FF", "#000000", "#FFB347", "#6CB8FF", "#6CCB5F", "#FCE100", "#FF99A4", "#C8A2FF", "#FF4343" };
            string[] k = { "BG", "CARD", "HOVER", "LINE", "FG", "DIM", "ACCENT", "ONACCENT", "WARN", "BLUE", "GREEN", "YELLOW", "RED", "PURPLE", "ALARM" };
            for (int i = 0; i < k.Length; i++) x = x.Replace("%" + k[i] + "%", c[i]);
            Resources.MergedDictionaries.Clear();
            Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(x));
        }

        public static void DarkTitle(Window w)
        {
            int dark = Me.light == true ? 0 : 1;
            Native.DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(w).Handle, 20, ref dark, 4);
        }

        public void OpenSettings()
        {
            if (settings == null)
            {
                settings = new SettingsWindow();
                settings.Closed += delegate { settings = null; };
                settings.Show();
            }
            if (settings.WindowState == WindowState.Minimized) settings.WindowState = WindowState.Normal;
            settings.Activate();
        }

        // Nach dem Wiederherstellen: alles neu aufbauen und das Ergebnis im selben Reiter melden
        public void Reload(string message)
        {
            Notifier.ClosePinned();
            if (settings != null) settings.Close();
            History.Clear();
            ItemsChanged();
            OpenSettings();
            settings.ShowBackup(message);
        }

        // Alles Sichtbare neu aufbauen, dazu die Namen der PC-Sensoren in Home Assistant
        public void ChangeLanguage()
        {
            L.Use(Cfg.Language);
            Notifier.ClosePinned();
            SettingsWindow old = settings;
            if (old != null)
            {
                var fresh = new SettingsWindow();
                fresh.TakePlace(old);
                old.Close();
                settings = fresh;
                settings.Closed += delegate { settings = null; };
                settings.Show();
            }
            Cfg.Save();
            Pc.Reset();
            Updates.Forget();
            Hub.Sync(Cfg, c => c.Status != Link.Online);  // die Fehlermeldung stuende sonst noch in der alten Sprache da
            bar.Rebuild();
        }

        QuickSearch search;

        // Noch einmal dasselbe Kuerzel schliesst sie wieder
        public void OpenSearch()
        {
            if (!Hub.LoggedIn) { OpenSettings(); return; }
            if (search != null) { search.Finish(); return; }
            search = new QuickSearch();
            search.Closed += delegate { search = null; };
            search.Show();
            search.Activate();
        }

        public void OpenHa() { OpenHa(Client); }

        // Die eingestellte Seite gibt es nur im ersten System
        void OpenHa(HaClient c)
        {
            string u = Config.NormalizeUrl(c.Address);
            if (u != null) Browse(u + "/" + (c == Client ? (Cfg.StartPath ?? "").Trim().TrimStart('/') : ""));
        }

        // Je System ein Eintrag zum Oeffnen im Browser, oder nur einer, wenn es keine weiteren gibt
        public IEnumerable<KeyValuePair<string, Action>> Doors()
        {
            HaClient[] on = Hub.All.Where(c => c == Client || c.Home.Secret != null).ToArray();
            return on.Select(c => new KeyValuePair<string, Action>(on.Length == 1 ? L.T("Home Assistant öffnen") : L.T("{0} öffnen", c.Title), () => OpenHa(c))).ToList();
        }

        public static void Browse(string url)
        {
            try { Process.Start(url); }
            catch (Exception e) { Me.Notifier.Show(L.T("Browser nicht geöffnet"), e.Message); }
        }

        // Neu verbinden nur, wo sich Adresse, Anmeldung oder Auswahl der Entitaeten geaendert hat
        public void Connect() { Hub.Sync(Cfg); }

        public void ItemsChanged()
        {
            Cfg.Save();
            Connect();
            bar.Rebuild();
            bar.Keys.Apply(Cfg.Hotkeys);
        }

        public static bool Autostart
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(RunName) != null; }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                    if (value) k.SetValue(RunName, "\"" + Assembly.GetExecutingAssembly().Location + "\"");
                    else k.DeleteValue(RunName, false);
            }
        }

        // Randloses Fenster ueber allen anderen. passive: nimmt nie den Fokus und wartet ausserhalb des Bildschirms auf seinen Platz
        public static void Float(Window w, bool passive)
        {
            w.WindowStyle = WindowStyle.None;
            w.ResizeMode = ResizeMode.NoResize;
            w.AllowsTransparency = true;
            w.Background = Brushes.Transparent;
            w.ShowInTaskbar = false;
            w.Topmost = true;
            w.FontFamily = Ui;
            w.UseLayoutRounding = true;
            if (!passive) return;
            w.ShowActivated = w.Focusable = false;
            w.Left = w.Top = -10000;
            w.SourceInitialized += delegate { Native.NeverActivate(w); };
        }

        // Abgerundete Flaeche, die solche Fenster ausfuellt
        public static Border Frame(UIElement child)
        {
            var b = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = child };
            b.SetResourceReference(Border.BackgroundProperty, "Bg");
            b.SetResourceReference(Border.BorderBrushProperty, "Line");
            return b;
        }

        public static TextBlock Text(string s, double size, string brush)
        {
            var t = new TextBlock { Text = s, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return t;
        }

        public static TextBlock IconText(string glyph, double size, string brush)
        {
            TextBlock t = Text(glyph, size, brush);
            t.FontFamily = IconFont;
            t.Visibility = glyph == "" ? Visibility.Collapsed : Visibility.Visible;
            return t;
        }

        static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        public static readonly FontFamily Ui = new FontFamily("Segoe UI Variable Text, Segoe UI");
    }
}
