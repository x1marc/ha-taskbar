using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace HaTaskbar
{
    // Adressen und Anmeldung eines Home Assistant, im Reiter Verbindung
    public class HomePanel : StackPanel
    {
        static HomePanel waiting;  // Anmeldung im Browser laeuft, davon geht nur eine auf einmal

        readonly Config cfg = App.Me.Cfg;
        readonly Home home;
        readonly Action<bool> changed;  // true = das System ist weg
        readonly TextBox name = new TextBox(), url = new TextBox(), url2 = new TextBox();
        readonly TextBlock awayNote = App.Text("", 13, "Dim");
        readonly PasswordBox token = new PasswordBox();
        readonly TextBlock status = App.Text("", 13, "Dim");
        readonly Button login = new Button { Content = L.T("Im Browser anmelden") };
        readonly Button logout = new Button { Content = L.T("Abmelden") };
        readonly Ask ask = new Ask();
        CancellationTokenSource loginCts;
        string lastStatus;

        bool First { get { return home.Id == null; } }

        public HomePanel(Home home, Action<bool> changed)
        {
            this.home = home;
            this.changed = changed;
            if (cfg.More.Count > 0) AddName();

            url.Text = home.Url ?? "";
            Children.Add(SettingsWindow.Labeled(L.T("Adresse"), url));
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
            Children.Add(line);

            Children.Add(WithButton(L.T("Oder Token"), token, L.T("Langlebiges Zugriffstoken"), null, UseToken));

            url2.Text = home.Url2 ?? "";
            url2.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) UseAway(); };
            FrameworkElement row = WithButton(First ? L.T("Unterwegs") : L.T("2. Adresse"), url2, First ? L.T("Adresse für unterwegs") : L.T("2. Adresse"), First ? L.T("Adresse für unterwegs übernehmen") : L.T("2. Adresse übernehmen"), UseAway);
            row.Margin = new Thickness(0, 16, 0, 8);
            Children.Add(row);
            TextBlock hint = SettingsWindow.Wrap(First
                ? L.T("Zweite Adresse, unter der dein Home Assistant von außerhalb erreichbar ist, z. B. https://…ui.nabu.casa. Zu Hause nimmt die App die erste, sonst diese, und wechselt selbst. Leer lassen, wenn du keine hast.")
                : L.T("Meist reicht oben die Adresse, unter der dieses System von außerhalb erreichbar ist, z. B. https://…ui.nabu.casa. Bist du mit dem PC auch dort, trag oben die Adresse im dortigen Netz ein und hier die von außerhalb."));
            hint.Margin = new Thickness(100, 0, 0, 8);
            Children.Add(hint);
            awayNote.TextWrapping = TextWrapping.Wrap;
            awayNote.Margin = new Thickness(100, 0, 0, 0);
            Children.Add(awayNote);
            ShowStatus();
        }

        void AddName()
        {
            name.Text = HaClient.TitleOf(home);
            name.TextChanged += delegate { home.Name = name.Text.Trim() == "" ? null : name.Text.Trim(); changed(false); };
            var d = new DockPanel();
            if (!First)
            {
                var remove = new Button { Content = L.T("Entfernen"), Margin = new Thickness(8, 0, 0, 0) };
                AutomationProperties.SetName(remove, L.T("{0} entfernen", name.Text));
                remove.Click += delegate
                {
                    if (ask.Confirmed("")) { Remove(); return; }
                    remove.Content = L.T("Wirklich entfernen?");
                    status.Text = L.T("Damit verschwinden auch die Werte dieses Systems: {0}", cfg.Items.Count(i => Hub.HomeId(i.Entity) == home.Id));
                };
                remove.LostKeyboardFocus += delegate { ask.Forget(); remove.Content = L.T("Entfernen"); lastStatus = null; ShowStatus(); };
                DockPanel.SetDock(remove, Dock.Right);
                d.Children.Add(remove);
            }
            d.Children.Add(name);
            Children.Add(SettingsWindow.Labeled(L.T("Name"), d));
            AutomationProperties.SetName(name, L.T("Name des Systems"));
        }

        static FrameworkElement WithButton(string label, Control field, string fieldName, string buttonName, Action use)
        {
            var b = new Button { Content = L.T("Übernehmen"), Margin = new Thickness(8, 0, 0, 0) };
            if (buttonName != null) AutomationProperties.SetName(b, buttonName);
            b.Click += delegate { use(); };
            var d = new DockPanel();
            DockPanel.SetDock(b, Dock.Right);
            d.Children.Add(b);
            d.Children.Add(field);
            AutomationProperties.SetName(field, fieldName);
            return (FrameworkElement)SettingsWindow.Labeled(label, d);
        }

        HaClient Client { get { return App.Me.Hub.All.FirstOrDefault(c => c.Home == home); } }

        public void Cancel() { if (loginCts != null) loginCts.Cancel(); }

        public void ShowStatus()
        {
            HaClient c = Client;
            if (loginCts != null || c == null) return;
            logout.Visibility = home.Secret == null ? Visibility.Collapsed : Visibility.Visible;
            bool one = c.Address == home.Url;
            string s = c.Status == Link.Online ? (home.Url2 == null ? L.T("Verbunden")
                    : First ? (one ? L.T("Verbunden (zu Hause)") : L.T("Verbunden (unterwegs)"))
                    : one ? L.T("Verbunden (1. Adresse)") : L.T("Verbunden (2. Adresse)"))
                : c.Status == Link.Connecting ? L.T("Verbinde …")
                : c.Status == Link.Offline ? L.T("Nicht erreichbar: ") + c.Error
                : c.Error ?? L.T("Noch nicht angemeldet");
            if (s == lastStatus) return;  // laufende Messwerte sollen Hinweise nicht ueberschreiben
            status.Text = lastStatus = s;
        }

        // Jede Adresse gehoert zu genau einem System, sonst kaeme dasselbe doppelt oder eine Anmeldung beim falschen an
        string TakenBy(string u)
        {
            Home other = cfg.Homes.FirstOrDefault(h => h != home && h.Secret != null && (h.Url == u || h.Url2 == u));
            return other == null ? null : L.T("Diese Adresse gehört schon zu „{0}“. Nimm für dieses System eine andere, z. B. seine IP-Adresse.", HaClient.TitleOf(other));
        }

        bool TakeUrl(out string u)
        {
            u = Config.NormalizeUrl(url.Text);
            string bad = u == null ? L.T("Diese Adresse ist ungültig. Beispiel: http://homeassistant.local:8123") : TakenBy(u);
            if (bad != null) { status.Text = bad; return false; }
            url.Text = u;
            awayNote.Text = u.StartsWith("http://", StringComparison.Ordinal) && !Config.IsLocal(u) ? Plain.Trim() : "";
            return true;
        }

        // Erst auf Knopfdruck: an eine halb getippte Adresse darf die Anmeldung nicht gehen
        async void UseAway()
        {
            string t = url2.Text.Trim(), u = null;
            if (t != "")
            {
                u = Config.NormalizeUrl(t.Contains("://") ? t : "https://" + t);
                string bad = u == null ? L.T("Diese Adresse ist ungültig. Beispiel: {0}", "https://example.duckdns.org")
                    : u == home.Url ? L.T("Das ist dieselbe Adresse wie oben.") : TakenBy(u);
                if (bad != null) { awayNote.Text = bad; return; }
            }
            url2.Text = u ?? "";
            awayNote.Text = u == null ? L.T("Gespeichert. Es gilt nur noch die erste Adresse.") : L.T("Prüfe …");
            home.Url2 = u;
            lastStatus = null;
            App.Me.Connect();
            cfg.Save();
            if (u == null) return;
            bool ok = await HaClient.Answers(u);
            if (home.Url2 != u) return;
            awayNote.Text = (ok ? L.T("Gespeichert, Home Assistant antwortet dort.") : L.T("Gespeichert. Von hier aus antwortet dort kein Home Assistant. Im eigenen Netz ist das bei manchen Routern normal, probiere es unterwegs aus."))
                + (u.StartsWith("http://", StringComparison.Ordinal) ? Plain : "");
        }

        static string Plain { get { return L.T(" Achtung: Ohne https geht deine Anmeldung unverschlüsselt über die Leitung. Das ist nur über ein VPN in Ordnung."); } }

        // Adresse und Zugangsdaten werden nur gemeinsam gespeichert: ein Token geht nie an eine andere Adresse.
        void SaveLogin(string u, string secret)
        {
            if (First)  // nur dort meldet sich dieser PC als Geraet
            {
                if (cfg.Url != u || secret == null) cfg.PcEnabled = false;  // nicht ungefragt beim naechsten Server anmelden
                if (cfg.Url != u) { cfg.PcHook = null; cfg.PcKnown.Clear(); cfg.PcPush = false; }
                App.Me.Pc.Reset();
            }
            home.Url = u;
            home.SetSecret(secret);
            History.Clear();
            lastStatus = null;
            changed(false);
            App.Me.ItemsChanged();
        }

        async void DoLogin()
        {
            if (loginCts != null) { loginCts.Cancel(); return; }
            string u;
            if (!TakeUrl(out u)) return;
            if (waiting != null) { status.Text = L.T("Schließe zuerst die andere Anmeldung ab oder brich sie ab."); return; }
            waiting = this;
            loginCts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            login.Content = L.T("Abbrechen");
            status.Text = L.T("Warte auf die Anmeldung im Browser …");
            string err = null, secret = null;
            try { secret = await Login.Run(u, loginCts.Token); }
            catch (OperationCanceledException) { err = L.T("Anmeldung abgebrochen"); }
            catch (Exception e) { err = L.T("Anmeldung fehlgeschlagen: ") + e.GetBaseException().Message; }
            loginCts = null;
            waiting = null;
            login.Content = L.T("Im Browser anmelden");
            if (secret == null) { status.Text = err; return; }
            if (!cfg.Homes.Contains(home)) { Task(HaClient.Revoke(u, secret.Substring(8))); return; }  // inzwischen entfernt
            SaveLogin(u, secret);
            Window w = Window.GetWindow(this);
            if (w != null && w.IsLoaded) w.Activate();
        }

        static async void Task(System.Threading.Tasks.Task t) { try { await t; } catch (Exception) { } }

        // Liefert, was dem Benutzer zu sagen ist. Vorher muss die Anmeldung hier schon geloescht sein.
        static async System.Threading.Tasks.Task<string> Revoke(string secret, string via)
        {
            // Selbst eingefuegte Token gehoeren dem Benutzer und bleiben in Home Assistant bestehen
            if (secret != null && secret.StartsWith("refresh:", StringComparison.Ordinal))
            {
                try { await HaClient.Revoke(via, secret.Substring(8)); }
                catch (Exception) { return L.T("Hier abgemeldet. Home Assistant war nicht erreichbar, der Zugang steht dort noch im Profil unter Sicherheit."); }
            }
            return null;
        }

        async void DoLogout()
        {
            string old = home.GetSecret(), via = Client.Address;
            SaveLogin(home.Url, null);
            string note = await Revoke(old, via);
            if (home.Secret == null) status.Text = note ?? L.T("Abgemeldet");
        }

        async void Remove()
        {
            Cancel();
            string old = home.GetSecret(), via = Client.Address, title = HaClient.TitleOf(home);
            cfg.Remove(home);
            History.Clear();
            changed(true);
            App.Me.ItemsChanged();
            string note = await Revoke(old, via);
            if (note != null) App.Me.Notifier.Show(title, note);
        }

        void UseToken()
        {
            string u, t = token.Password.Trim();
            if (t == "") { status.Text = L.T("Bitte zuerst ein Token einfügen."); return; }
            if (!TakeUrl(out u)) return;
            token.Clear();
            SaveLogin(u, "token:" + t);
        }
    }
}
