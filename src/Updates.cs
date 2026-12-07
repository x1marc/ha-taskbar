using System;
using System.Text.RegularExpressions;
using System.Windows.Threading;

namespace HaTaskbar
{
    // Fragt GitHub nach der neuesten Version. Laedt nichts herunter: ein Klick auf den Hinweis oeffnet die Seite.
    public class Updates
    {
        const string Api = "https://api.github.com/repos/x1marc/ha-taskleiste/releases/latest";
        public const string Page = "https://github.com/x1marc/ha-taskleiste/releases/latest";
        static readonly Version Own = typeof(App).Assembly.GetName().Version;
        public static string Current { get { return Own.ToString(Own.Build > 0 ? 3 : 2); } }

        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        public string Newer;        // null = keine bekannt
        public string Note = "";
        public bool Busy;
        public event Action Changed;

        public void Start()
        {
            timer.Tick += delegate
            {
                timer.Interval = TimeSpan.FromDays(1);
                if (!App.Me.Cfg.NoUpdateCheck) Check();
            };
            timer.Start();  // beim Hochfahren ist das Netz oft noch nicht da, deshalb erst nach einer Minute
        }

        public async void Check()
        {
            if (Busy) return;
            Busy = true;
            Say(L.T("Prüfe …"));
            string note;
            try
            {
                var r = await HaClient.GetJson(Api);
                Match m = Regex.Match(Convert.ToString(r["tag_name"]), @"^v?(\d+\.\d+(\.\d+)?)$");
                Version v;
                Newer = m.Success && Version.TryParse(m.Groups[1].Value, out v) && v > Own ? m.Groups[1].Value : null;
                note = Newer == null ? L.T("Du hast die neueste Version") : L.T("Version {0} ist verfügbar", Newer);
            }
            catch (Exception)  // kein Internet, GitHub nicht erreichbar: in einer Stunde noch einmal
            {
                note = L.T("GitHub ist nicht erreichbar");
                timer.Stop();
                timer.Interval = TimeSpan.FromHours(1);
                timer.Start();
            }
            Busy = false;
            Say(note);
            Config cfg = App.Me.Cfg;
            if (Newer == null || cfg.UpdateSeen == Newer || cfg.NoUpdateCheck) return;
            cfg.UpdateSeen = Newer;  // jede Version nur einmal melden, in den Einstellungen steht sie weiterhin
            cfg.Save();
            App.Me.Notifier.Stack.Add(new Card
            {
                Tag = "\u0001update", Title = "HA Taskleiste", Text = L.T("Version {0} ist verfügbar. Zum Herunterladen anklicken.", Newer),
                Link = Page, Seconds = 60, Silent = true
            });
        }

        // Nach dem Wechsel der Sprache
        public void Forget() { Say(Newer == null ? "" : L.T("Version {0} ist verfügbar", Newer)); }

        void Say(string s)
        {
            Note = s;
            if (Changed != null) Changed();
        }
    }
}
