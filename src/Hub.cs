using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace HaTaskbar
{
    using Dict = Dictionary<string, object>;

    // Ein Home Assistant: Adressen und Anmeldung. Das erste steckt in Config selbst, weitere in Config.More.
    public class Home
    {
        public string Id { get; set; }           // null = das erste. Sonst ein kurzes Kennzeichen, das hinter den Entitaeten steht.
        public string Name { get; set; }
        public string Url { get; set; }
        public string Url2 { get; set; }         // dasselbe Home Assistant von ausserhalb, darf fehlen
        public string Secret { get; set; }       // DPAPI-verschluesselt: "refresh:..." oder "token:..."

        public void SetSecret(string plain) { Secret = Config.Protect(plain); }
        public string GetSecret() { return Config.Unprotect(Secret); }
    }

    // Verteilt Anfragen auf die verbundenen Systeme. Entitaeten weiterer Systeme heissen hier "light.flur@a1b2",
    // denn beide koennen ein "light.flur" haben. Entitaets-IDs selbst enthalten nie ein "@".
    public class Hub
    {
        public event Action Changed;
        volatile HaClient[] all = new HaClient[0];

        public HaClient[] All { get { return all; } }
        public HaClient Main { get { return all[0]; } }

        public Hub(Config cfg) { Pair(cfg); }

        public static string Plain(string id) { int n = id.IndexOf('@'); return n < 0 ? id : id.Substring(0, n); }
        public static string HomeId(string id) { int n = id.IndexOf('@'); return n < 0 ? null : id.Substring(n + 1); }

        // null = dieses System gibt es nicht mehr
        public HaClient Of(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            string home = HomeId(id);
            return all.FirstOrDefault(c => c.Home.Id == home);
        }

        HaClient Need(string id)
        {
            HaClient c = Of(id);
            if (c == null) throw new InvalidOperationException(L.T("Keine Verbindung zu Home Assistant."));
            return c;
        }

        // ---------- Verbindungen ----------

        void Pair(Config cfg)
        {
            HaClient[] old = all;
            all = cfg.Homes.Select(h => old.FirstOrDefault(c => c.Home == h) ?? Create(h)).ToArray();
            foreach (HaClient c in old.Except(all)) c.Dispose();
        }

        HaClient Create(Home h)
        {
            var c = new HaClient(h);
            c.Changed += delegate { Action a = Changed; if (a != null) a(); };
            return c;
        }

        // Verbindet nur neu, was sich geaendert hat. again: trotzdem neu verbinden
        public void Sync(Config cfg, Func<HaClient, bool> again = null)
        {
            Pair(cfg);
            foreach (HaClient c in all)
            {
                string[] ids = cfg.IdsOf(c.Home);
                string what = string.Join("\n", new[] { c.Home.Url, c.Home.Url2, c.Home.Secret }.Concat(ids).Select(x => x ?? "").ToArray());
                if (c.Started == what && (again == null || !again(c))) continue;
                c.Started = what;
                c.Start(ids);
            }
        }

        public void Stop() { foreach (HaClient c in all) c.Stop(); }

        public bool LoggedIn { get { return all.Any(c => c.Status != Link.NoLogin); } }
        public Link Status(string id) { HaClient c = Of(id); return c == null ? Link.NoLogin : c.Status; }

        // Aendert sich, wenn eine Verbindung dazukommt: dann ist eine geladene Liste aller Geraete veraltet
        public int Version { get { return all.Sum(c => c.Sessions); } }

        // Was gerade nicht verbunden ist, sonst null
        public string Trouble()
        {
            var lines = new List<string>();
            foreach (HaClient c in all)
            {
                string s = c.Status == Link.Online ? null
                    : c.Status == Link.Connecting ? L.T("Verbinde mit Home Assistant …")
                    : c.Status == Link.Offline ? L.T("Home Assistant nicht erreichbar: ") + c.Error : c.Error;
                if (s != null) lines.Add(all.Length == 1 ? s : c.Title + ": " + s);
            }
            return lines.Count == 0 ? null : string.Join("\n", lines.ToArray());
        }

        // ---------- Namen ----------

        // Name des Systems, beim ersten null
        public string Place(string id) { HaClient c = HomeId(id) == null ? null : Of(id); return c == null ? null : c.Title; }

        // Entitaets-ID, wie sie der Benutzer kennt
        public string Label(string id) { string p = Place(id); return p == null ? Plain(id) : p + " · " + Plain(id); }

        // ---------- Entitaeten ----------

        public bool IsMinor(string id) { HaClient c = Of(id); return c != null && c.IsMinor(Plain(id)); }
        public EntityState Get(string id) { HaClient c = Of(id); return c == null ? null : c.Get(Plain(id)); }
        public Task CallService(string domain, string service, string id, Dict data) { return Need(id).CallService(domain, service, Plain(id), data); }
        public Task<byte[]> Picture(string id) { return Need(id).Picture(Plain(id)); }
        public Task<string> StreamUrl(string id) { return Need(id).StreamUrl(Plain(id)); }

        // Fragt alle verbundenen Systeme. Antwortet eins nicht, zaehlen die anderen.
        async Task<List<T>> Ask<T>(Func<HaClient, Task<T>> ask)
        {
            HaClient[] on = all.Where(c => c.Connection != null).ToArray();
            if (on.Length == 0) on = new[] { Main };  // meldet, dass die Verbindung fehlt
            Task<T>[] tasks = on.Select(ask).ToArray();
            try { await Task.WhenAll(tasks); }
            catch (Exception) { if (tasks.All(t => t.Status != TaskStatus.RanToCompletion)) throw; }
            return tasks.Where(t => t.Status == TaskStatus.RanToCompletion).Select(t => t.Result).ToList();
        }

        public async Task<List<KeyValuePair<string, EntityState>>> GetAll() { return (await Ask(c => c.GetAll())).SelectMany(x => x).ToList(); }

        // Immer frisch, der Benutzer hat die Raeume vielleicht gerade erst angelegt
        public async Task<Dictionary<string, string>> Rooms() { return (await Ask(c => c.Rooms(true))).SelectMany(x => x).ToDictionary(x => x.Key, x => x.Value); }
    }
}
