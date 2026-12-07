using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows.Threading;

namespace HaTaskbar
{
    // Fragt GitHub nach der neuesten Version. Geladen und ersetzt wird erst auf Knopfdruck.
    public class Updates
    {
        const string Api = "https://api.github.com/repos/x1marc/ha-taskleiste/releases/latest";
        public const string Page = "https://github.com/x1marc/ha-taskleiste/releases/latest";
        const string Files = "https://github.com/x1marc/ha-taskleiste/releases/download/";
        static readonly Version Own = typeof(App).Assembly.GetName().Version;
        public static string Current { get { return Own.ToString(Own.Build > 0 ? 3 : 2); } }

        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        public string Newer;        // null = keine bekannt
        string file, hash;          // EXE der neuen Version und ihre Pruefsumme laut GitHub
        public string Note = "";
        public bool Busy;
        public event Action Changed;

        public void Start()
        {
            timer.Tick += delegate
            {
                timer.Interval = TimeSpan.FromDays(1);
                CleanUp();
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
                FindFile(r);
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
            Tell(L.T("Version {0} ist verfügbar", Newer), true);
        }

        // ---------- Installieren ----------

        public bool CanInstall { get { return Newer != null && file != null; } }

        void FindFile(Dictionary<string, object> release)
        {
            file = hash = null;
            object list;
            if (Newer == null || !release.TryGetValue("assets", out list) || !(list is IEnumerable)) return;
            foreach (var a in ((IEnumerable)list).OfType<Dictionary<string, object>>())
            {
                object url, digest;
                if (!a.TryGetValue("browser_download_url", out url) || !a.TryGetValue("digest", out digest)) continue;
                string u = url as string ?? "", d = digest as string ?? "";
                if (!u.StartsWith(Files, StringComparison.Ordinal) || !u.EndsWith("/HATaskleiste.exe", StringComparison.Ordinal) || !Regex.IsMatch(d, "^sha256:[0-9a-f]{64}$")) continue;
                file = u;
                hash = d.Substring(7);
            }
        }

        void Tell(string text, bool install)
        {
            var c = new Card { Tag = "\u0001update", Title = "HA Taskleiste", Text = text, Seconds = 60, Silent = true };
            if (install && CanInstall) c.Buttons.Add(new KeyValuePair<string, Action>(L.T("Jetzt installieren"), Install));
            c.Buttons.Add(new KeyValuePair<string, Action>(install && CanInstall || Newer == null ? L.T("Was ist neu?") : L.T("Herunterladen"), () => App.Browse(Page)));
            App.Me.Notifier.Stack.Add(c);
        }

        public async void Install()
        {
            if (Busy || !CanInstall) return;
            Busy = true;
            string version = Newer, err = null;
            Say(L.T("Lade Version {0} …", version));
            try
            {
                byte[] b;
                using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3), MaxResponseContentBufferSize = 50000000 }) b = await http.GetByteArrayAsync(file);
                Replace(b, version);
            }
            catch (Exception e) { err = e.GetBaseException().Message; }
            Busy = false;
            if (err == null) { App.Me.Shutdown(); return; }  // die neue Version wartet schon darauf
            Say(L.T("Version {0} ist verfügbar", version));
            Tell(L.T("Version {0} wurde nicht installiert: {1}", version, err), false);
        }

        static string Exe { get { return Assembly.GetExecutingAssembly().Location; } }

        // Eine laufende EXE laesst sich nicht ueberschreiben, aber umbenennen
        void Replace(byte[] b, string version)
        {
            string fresh = Exe + ".neu", old = Exe + ".alt";
            using (SHA256 sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(b)).Replace("-", "").ToLowerInvariant() != hash) throw new InvalidDataException(L.T("Die Datei kam beschädigt an."));
            File.WriteAllBytes(fresh, b);
            AssemblyName n = AssemblyName.GetAssemblyName(fresh);
            if (n.Name != "HATaskleiste" || Short(n.Version) != Short(new Version(version)))
            {
                File.Delete(fresh);
                throw new InvalidDataException(L.T("Die Datei gehört nicht zu dieser Version."));
            }
            File.Delete(old);
            File.Move(Exe, old);
            try
            {
                File.Move(fresh, Exe);
                string args = "--after " + Process.GetCurrentProcess().Id + " --config \"" + App.Me.Cfg.FilePath + "\"";
                Process.Start(new ProcessStartInfo(Exe, args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Exe) });
            }
            catch (Exception)
            {
                File.Delete(Exe);
                File.Move(old, Exe);
                throw;
            }
        }

        static string Short(Version v) { return v.Major + "." + v.Minor + "." + Math.Max(0, v.Build); }

        // Beim Start der neuen Version: erst wenn die alte beendet ist
        public static void WaitFor(string pid)
        {
            int id;
            if (!int.TryParse(pid, out id)) return;
            try { using (Process p = Process.GetProcessById(id)) p.WaitForExit(60000); }
            catch (ArgumentException) { }  // schon beendet
        }

        public void Installed() { Tell(L.T("Version {0} ist installiert", Current), false); }

        // Die alte Version bleibt liegen, bis die neue eine Minute lief
        static void CleanUp()
        {
            foreach (string f in new[] { Exe + ".alt", Exe + ".neu" })
                try { File.Delete(f); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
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
