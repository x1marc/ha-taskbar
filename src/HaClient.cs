using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace HaTaskbar
{
    using Dict = Dictionary<string, object>;

    public class EntityState
    {
        public string State;
        public Dict Attr = new Dict();
        public HaClient From;
        // Verbunden und vom Geraet selbst nicht abgemeldet: laesst sich bedienen
        public bool Usable { get { return From != null && From.Status == Link.Online && State != "unavailable"; } }

        public double? N(string key)
        {
            double v;
            return double.TryParse(A(key), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : (double?)null;
        }

        // Was ein Geraet kann, steht als Bitfeld im Attribut supported_features
        public bool Can(int feature) { return ((int)(N("supported_features") ?? 0) & feature) != 0; }

        public EntityState With(double value)
        {
            return new EntityState { State = value.ToString(System.Globalization.CultureInfo.InvariantCulture), Attr = Attr, From = From };
        }

        public string A(string key)
        {
            object v;
            return Attr.TryGetValue(key, out v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : null;
        }
    }

    public class HttpStatusException : Exception
    {
        public readonly System.Net.HttpStatusCode Code;
        public HttpStatusException(System.Net.HttpStatusCode c) : base(L.T("Home Assistant meldet HTTP ") + (int)c) { Code = c; }
    }

    public class AuthException : Exception { public AuthException(string m) : base(m) { } }

    public enum Link { NoLogin, Connecting, Online, Offline }

    // Haelt eine WebSocket-Verbindung zu Home Assistant und abonniert nur die gewaehlten Entitaeten.
    public class HaClient
    {
        public event Action Changed;
        public ConcurrentDictionary<string, EntityState> States = new ConcurrentDictionary<string, EntityState>();
        public volatile Link Status = Link.NoLogin;
        public volatile string Error;

        static readonly HttpClient Http = NewHttp();

        static HttpClient NewHttp()
        {
            // Ueblich sind zwei je Server: zwei haengende Kamerabilder hielten alles andere auf
            System.Net.ServicePointManager.DefaultConnectionLimit = 10;
            return new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        }

        // Fuer die Frage, ob an einer Adresse Home Assistant antwortet
        static readonly HttpClient Quick = new HttpClient { Timeout = TimeSpan.FromSeconds(4), MaxResponseContentBufferSize = 100000 };

        CancellationTokenSource cts;
        volatile string baseUrl;
        string login;
        readonly SemaphoreSlim nudge = new SemaphoreSlim(0);  // das Netzwerk hat sich geaendert

        public readonly Home Home;
        public string Started;         // womit zuletzt verbunden wurde, fuer Hub.Sync
        public volatile int Sessions;  // zaehlt die gelungenen Verbindungen

        public HaClient(Home home)
        {
            Home = home;
            System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += Nudge;
        }

        void Nudge(object s, EventArgs e) { nudge.Release(); }

        // Das System wurde entfernt
        public void Dispose()
        {
            System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged -= Nudge;
            Stop();
            Changed = null;
        }

        public static string TitleOf(Home h) { return !string.IsNullOrWhiteSpace(h.Name) ? h.Name : h.Id == null ? L.T("Zuhause") : "Home Assistant"; }
        public string Title { get { return TitleOf(Home); } }

        // Name einer Entitaet dieses Systems in der App
        public string Full(string id) { return Home.Id == null ? id : id + "@" + Home.Id; }

        // Adresse der jetzigen Verbindung: zu Hause oder unterwegs
        public string Address { get { return baseUrl; } }
        volatile Session session;

        class Session
        {
            public ClientWebSocket Ws = new ClientWebSocket();
            public SemaphoreSlim SendLock = new SemaphoreSlim(1);
            public ConcurrentDictionary<int, TaskCompletionSource<object>> Pending =
                new ConcurrentDictionary<int, TaskCompletionSource<object>>();
            public ConcurrentDictionary<int, Action<Dict>> Handlers = new ConcurrentDictionary<int, Action<Dict>>();
            public int NextId = 1;
            public CancellationToken Ct;

            // HA verlangt aufsteigende IDs, deshalb wird die ID erst unter der Sendesperre vergeben.
            public async Task Send(Dict msg, TaskCompletionSource<object> reply, bool withId, Action<Dict> handler = null)
            {
                await SendLock.WaitAsync(Ct).ConfigureAwait(false);
                try
                {
                    if (withId)
                    {
                        int id = NextId++;
                        msg["id"] = id;
                        if (reply != null) Pending[id] = reply;
                        if (handler != null) Handlers[id] = handler;
                    }
                    byte[] b = Encoding.UTF8.GetBytes(Json().Serialize(msg));
                    await Ws.SendAsync(new ArraySegment<byte>(b), WebSocketMessageType.Text, true, Ct).ConfigureAwait(false);
                }
                finally { SendLock.Release(); }
            }

            public async Task<object> Call(Dict msg, Action<Dict> handler = null)
            {
                var tcs = new TaskCompletionSource<object>();
                try
                {
                    await Send(msg, tcs, true, handler).ConfigureAwait(false);
                    if (await Task.WhenAny(tcs.Task, Task.Delay(15000, Ct)).ConfigureAwait(false) != tcs.Task)
                        throw new TimeoutException(L.T("Home Assistant antwortet nicht."));
                    return await tcs.Task.ConfigureAwait(false);
                }
                finally
                {
                    object id; TaskCompletionSource<object> x;
                    if (msg.TryGetValue("id", out id)) Pending.TryRemove((int)id, out x);
                }
            }
        }

        static JavaScriptSerializer Json()
        {
            return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 };
        }

        public void Start(string[] ids)
        {
            Stop();
            States = new ConcurrentDictionary<string, EntityState>();
            baseUrl = Home.Url;
            string secret = Home.GetSecret();
            if (secret == null) { Set(Link.NoLogin, null); return; }
            cts = new CancellationTokenSource();
            CancellationToken ct = cts.Token;
            string home = Home.Url, away = Home.Url2 == Home.Url ? null : Home.Url2;
            login = secret;
            var states = States;
            Set(Link.Connecting, null);
            Task.Run(() => Loop(home, away, secret, ids, states, ct));
        }

        public void Stop()
        {
            if (cts != null) { cts.Cancel(); cts = null; }
            session = null;
        }

        void Set(Link s, string err)
        {
            Status = s; Error = err;
            Raise();
        }
        void Raise() { Action c = Changed; if (c != null) c(); }

        // Antwortet dort Home Assistant? Fragt ohne Zugangsdaten: in einem fremden Netz kann hinter der Adresse von zu Hause
        // irgendein anderes Geraet stehen, das die Anmeldung nicht bekommen soll.
        public static async Task<bool> Answers(string url)
        {
            try { return (await Quick.GetStringAsync(url + "/manifest.json").ConfigureAwait(false)).Contains("\"Home Assistant\""); }
            catch (Exception) { return false; }
        }

        // away: zweite Adresse, darf fehlen. Dann gilt immer die erste.
        async Task Loop(string home, string away, string secret, string[] ids,
            ConcurrentDictionary<string, EntityState> states, CancellationToken ct)
        {
            int wait = 2;
            var refused = new Dictionary<string, string>();  // Adresse, die die Anmeldung ablehnt, mit Begruendung
            while (!ct.IsCancellationRequested)
            {
                string err = null, url = home; bool wasOnline = false, moved = false, lost = false;
                try
                {
                    if (away != null && (refused.ContainsKey(home) || !await Answers(home).ConfigureAwait(false))) url = away;
                    if (ct.IsCancellationRequested) return;
                    if (refused.TryGetValue(url, out err)) throw new IOException(err);  // nicht immer wieder vergeblich anmelden, sonst sperrt HA den Absender
                    baseUrl = url;
                    string token = await GetToken(url, secret, ct).ConfigureAwait(false);
                    Func<CancellationToken, Task> leave = null;
                    if (away != null && !refused.ContainsKey(home)) leave = t => Elsewhere(home, url == home, () => { moved = true; }, t);
                    await Run(url, token, ids, states, () => { wasOnline = true; }, leave, ct).ConfigureAwait(false);
                    err = L.T("Verbindung getrennt");
                }
                catch (AuthException e)
                {
                    err = e.Message;
                    refused[url] = err;
                    lost = away == null || refused.Count == 2;
                    moved = !lost && url == home;  // gleich die zweite versuchen
                }
                catch (Exception e) { err = e.GetBaseException().Message; }
                if (ct.IsCancellationRequested) return;
                session = null;
                if (moved) { Set(Link.Connecting, null); continue; }
                // Abgelehnt: erst im naechsten Netzwerk noch einmal. Am anderen Ort kann unter derselben Adresse ein anderes Home Assistant stehen.
                Set(lost ? Link.NoLogin : Link.Offline, err);
                wait = wasOnline ? 2 : Math.Min(wait * 2, 60);
                try
                {
                    if (lost) while (nudge.Wait(0)) { }
                    if (!await nudge.WaitAsync(lost ? Timeout.Infinite : wait * 1000, ct).ConfigureAwait(false)) continue;
                    // Anderes Netzwerk: kurz warten, bis es steht, dann alles neu versuchen
                    await Task.Delay(1500, ct).ConfigureAwait(false);
                    while (nudge.Wait(0)) { }
                }
                catch (OperationCanceledException) { return; }
                wait = 2;
                refused.Clear();
            }
        }

        // Kehrt zurueck, sobald die andere Adresse die richtige ist: zu Hause angekommen oder von dort weg
        async Task Elsewhere(string home, bool atHome, Action moved, CancellationToken ct)
        {
            int failed = 0;
            while (true)
            {
                // Zu Hause reicht es, auf Aenderungen am Netzwerk zu achten. Unterwegs zusaetzlich jede Minute nachsehen.
                if (failed == 0) await nudge.WaitAsync(atHome ? Timeout.Infinite : 60000, ct).ConfigureAwait(false);
                await Task.Delay(1500, ct).ConfigureAwait(false);
                while (nudge.Wait(0)) { }
                bool there = await Answers(home).ConfigureAwait(false);
                failed = atHome && !there ? failed + 1 : 0;
                if (there != atHome && (!atHome || failed == 2)) { moved(); return; }
            }
        }

        async Task Run(string url, string token, string[] ids,
            ConcurrentDictionary<string, EntityState> states, Action online, Func<CancellationToken, Task> leave, CancellationToken outer)
        {
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(outer))
            {
                var s = new Session { Ct = linked.Token };
                try
                {
                    linked.CancelAfter(15000);  // Frist fuer den Verbindungsaufbau, danach Lebenszeichen-Frist
                    await s.Ws.ConnectAsync(new Uri("ws" + url.Substring(4) + "/api/websocket"), s.Ct).ConfigureAwait(false);
                    await Receive(s).ConfigureAwait(false);  // auth_required
                    await s.Send(new Dict { { "type", "auth" }, { "access_token", token } }, null, false).ConfigureAwait(false);
                    Dict r = await Receive(s).ConfigureAwait(false);
                    if (r == null) throw new IOException(L.T("Verbindung getrennt"));
                    if ((string)r["type"] == "auth_invalid") throw new AuthException(L.T("Anmeldung abgelehnt – bitte neu anmelden."));

                    if (ids.Length > 0)  // leere Liste hiesse fuer HA: alle Entitaeten
                        await s.Send(new Dict { { "type", "subscribe_entities" }, { "entity_ids", ids } }, null, true).ConfigureAwait(false);
                    states.Clear();
                    session = s;
                    rooms = null;
                    Sessions++;
                    online();
                    Set(Link.Online, null);
                    Task ping = Pinger(s);
                    if (leave != null) { Task go = Leave(leave, linked); }
                    while (true)
                    {
                        linked.CancelAfter(75000);
                        Dict m = await Receive(s).ConfigureAwait(false);
                        if (m == null) return;
                        Handle(s, m, states);
                    }
                }
                finally
                {
                    linked.Cancel();
                    foreach (var p in s.Pending.Values) p.TrySetException(new IOException(L.T("Verbindung getrennt")));
                    s.Ws.Dispose();
                }
            }
        }

        static async Task Leave(Func<CancellationToken, Task> wait, CancellationTokenSource connection)
        {
            try
            {
                await wait(connection.Token).ConfigureAwait(false);
                connection.Cancel();
            }
            catch (Exception) { }  // Verbindung ist schon weg
        }

        static async Task Pinger(Session s)
        {
            try
            {
                while (true)
                {
                    await Task.Delay(30000, s.Ct).ConfigureAwait(false);
                    await s.Send(new Dict { { "type", "ping" } }, null, true).ConfigureAwait(false);
                }
            }
            catch (Exception) { }  // Abbruch bemerkt die Empfangsschleife selbst
        }

        static async Task<Dict> Receive(Session s)
        {
            var buf = new ArraySegment<byte>(new byte[16384]);
            using (var ms = new MemoryStream())
            {
                while (true)
                {
                    WebSocketReceiveResult r = await s.Ws.ReceiveAsync(buf, s.Ct).ConfigureAwait(false);
                    if (r.MessageType == WebSocketMessageType.Close) return null;
                    ms.Write(buf.Array, 0, r.Count);
                    if (r.EndOfMessage) break;
                }
                return Json().Deserialize<Dict>(Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length));
            }
        }

        void Handle(Session s, Dict m, ConcurrentDictionary<string, EntityState> states)
        {
            string type = (string)m["type"];
            if (type == "result")
            {
                TaskCompletionSource<object> tcs;
                if (!s.Pending.TryGetValue((int)m["id"], out tcs)) return;
                if ((bool)m["success"]) tcs.TrySetResult(m["result"]);
                else tcs.TrySetException(new InvalidOperationException(Convert.ToString(((Dict)m["error"])["message"])));
            }
            else if (type == "event")
            {
                Action<Dict> own;
                if (s.Handlers.TryGetValue((int)m["id"], out own)) { own((Dict)m["event"]); return; }
                Apply((Dict)m["event"], states);
                Raise();
            }
        }

        // Komprimiertes Format von subscribe_entities: a = neu, c = geaendert, r = entfernt
        void Apply(Dict ev, ConcurrentDictionary<string, EntityState> states)
        {
            object o;
            if (ev.TryGetValue("a", out o))
                foreach (var kv in (Dict)o)
                {
                    var d = (Dict)kv.Value;
                    states[kv.Key] = new EntityState { State = Convert.ToString(d["s"]), Attr = d.ContainsKey("a") ? (Dict)d["a"] : new Dict(), From = this };
                }
            if (ev.TryGetValue("c", out o))
                foreach (var kv in (Dict)o)
                {
                    EntityState old;
                    if (!states.TryGetValue(kv.Key, out old)) continue;
                    var n = new EntityState { State = old.State, Attr = new Dict(old.Attr), From = this };
                    object p, x;
                    if (((Dict)kv.Value).TryGetValue("-", out p) && ((Dict)p).TryGetValue("a", out x))
                        foreach (object key in (System.Collections.IEnumerable)x) n.Attr.Remove((string)key);
                    if (((Dict)kv.Value).TryGetValue("+", out p))
                    {
                        if (((Dict)p).TryGetValue("s", out x)) n.State = Convert.ToString(x);
                        if (((Dict)p).TryGetValue("a", out x)) foreach (var a in (Dict)x) n.Attr[a.Key] = a.Value;
                    }
                    states[kv.Key] = n;
                }
            if (ev.TryGetValue("r", out o))
                foreach (object id in (System.Collections.IEnumerable)o) { EntityState x; states.TryRemove((string)id, out x); }
        }

        // null = nicht abonniert oder noch nicht gemeldet
        public EntityState Get(string id)
        {
            EntityState s;
            return !string.IsNullOrEmpty(id) && States.TryGetValue(id, out s) ? s : null;
        }

        Session Need()
        {
            Session s = session;
            if (s == null) throw new InvalidOperationException(L.T("Keine Verbindung zu Home Assistant."));
            return s;
        }

        public Task<object> Call(Dict msg) { return Need().Call(msg); }

        // Aendert sich mit jeder neuen Verbindung; Abonnements gelten nur fuer eine
        public object Connection { get { return session; } }

        // handler laeuft im Empfangs-Thread. Der Rueckgabewert beendet das Abonnement.
        public async Task<Action> Subscribe(Dict msg, Action<Dict> handler)
        {
            Session s = Need();
            Action<Dict> x;
            try { await s.Call(msg, handler).ConfigureAwait(false); }
            catch (Exception)
            {
                if (msg.ContainsKey("id")) s.Handlers.TryRemove((int)msg["id"], out x);
                throw;
            }
            int id = (int)msg["id"];
            return delegate
            {
                // Der Handler bleibt: bis HA das Abbestellen verarbeitet hat, kann noch etwas kommen
                Task ignored = s.Send(new Dict { { "type", "unsubscribe_events" }, { "subscription", id } }, null, true);
            };
        }

        // Aktion fuer "ausloesen oder umschalten"
        public static string Trigger(string domain)
        {
            return domain == "button" || domain == "input_button" ? "press" : domain == "scene" || domain == "script" ? "turn_on" : "toggle";
        }

        public Task CallService(string domain, string service, string entity, Dict data)
        {
            return Need().Call(new Dict {
                { "type", "call_service" }, { "domain", domain }, { "service", service },
                { "service_data", data ?? new Dict() }, { "target", new Dict { { "entity_id", entity } } } });
        }

        static Task<string> GetToken(string url, string secret, CancellationToken ct)
        {
            return secret.StartsWith("token:", StringComparison.Ordinal)
                ? Task.FromResult(secret.Substring(6)) : Refresh(url, secret.Substring(8), ct);
        }

        public Task<string> AccessToken() { return GetToken(baseUrl, login, CancellationToken.None); }

        // Bild einer Kamera. Die Adresse samt Kurzzeit-Schluessel liefert HA im Attribut entity_picture.
        public Task<byte[]> Picture(string entity)
        {
            EntityState s = Get(entity);
            string path = s == null ? null : s.A("entity_picture");
            if (path == null || !path.StartsWith("/api/", StringComparison.Ordinal)) throw new InvalidOperationException(L.T("Kein Bild"));
            return Http.GetByteArrayAsync(baseUrl + path);
        }

        // Adresse des Videos. Der Schluessel steckt darin; Home Assistant startet die Kamera beim ersten Abruf.
        public async Task<string> StreamUrl(string entity)
        {
            var r = (Dict)await Call(new Dict { { "type", "camera/stream" }, { "entity_id", entity } }).ConfigureAwait(false);
            return baseUrl + (string)r["url"];
        }

        public static async Task<Dict> GetJson(string url)
        {
            using (var m = new HttpRequestMessage(HttpMethod.Get, url))
            {
                m.Headers.UserAgent.ParseAdd("HATaskleiste");  // GitHub verlangt einen Namen
                using (HttpResponseMessage r = await Http.SendAsync(m).ConfigureAwait(false))
                {
                    r.EnsureSuccessStatusCode();
                    return Json().Deserialize<Dict>(await r.Content.ReadAsStringAsync().ConfigureAwait(false));
                }
            }
        }

        public static async Task<Dict> PostJson(string url, Dict body, string token)
        {
            using (var m = new HttpRequestMessage(HttpMethod.Post, url))
            {
                m.Content = new StringContent(Json().Serialize(body), Encoding.UTF8, "application/json");
                if (token != null) m.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                using (HttpResponseMessage r = await Http.SendAsync(m).ConfigureAwait(false))
                {
                    if (!r.IsSuccessStatusCode) throw new HttpStatusException(r.StatusCode);
                    string t = await r.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return t.StartsWith("{", StringComparison.Ordinal) ? Json().Deserialize<Dict>(t) : new Dict();
                }
            }
        }

        // Wie Rooms mit den Namen, die in der App gelten
        public async Task<List<KeyValuePair<string, EntityState>>> GetAll()
        {
            object r = await Need().Call(new Dict { { "type", "get_states" } }).ConfigureAwait(false);
            var list = new List<KeyValuePair<string, EntityState>>();
            foreach (object o in (System.Collections.IEnumerable)r)
            {
                var d = (Dict)o;
                list.Add(new KeyValuePair<string, EntityState>(Full((string)d["entity_id"]),
                    new EntityState { State = Convert.ToString(d["state"]), Attr = (Dict)d["attributes"], From = this }));
            }
            return list;
        }

        static IEnumerable<Dict> Rows(object list) { return ((System.Collections.IEnumerable)list).Cast<Dict>(); }

        static string Str(Dict d, string key) { object v; return d.TryGetValue(key, out v) ? v as string : null; }

        volatile Dictionary<string, string> rooms;  // gilt fuer eine Verbindung
        volatile HashSet<string> minor = new HashSet<string>();  // Diagnose, Einstellung oder versteckt. Bekannt nach Rooms.
        public bool IsMinor(string id) { return minor.Contains(id); }

        // Entitaet -> Raum. Der Raum haengt an der Entitaet selbst oder an ihrem Geraet. Bei weiteren Systemen steht deren Name davor.
        public async Task<Dictionary<string, string>> Rooms(bool fresh)
        {
            Dictionary<string, string> known = rooms;
            if (known != null && !fresh) return known;
            string place = Home.Id == null ? "" : Title + " · ";
            var names = Rows(await Call(new Dict { { "type", "config/area_registry/list" } }).ConfigureAwait(false)).ToDictionary(a => Str(a, "area_id"), a => Str(a, "name"));
            var devices = Rows(await Call(new Dict { { "type", "config/device_registry/list" } }).ConfigureAwait(false)).ToDictionary(d => Str(d, "id"), d => Str(d, "area_id"));
            var all = (Dict)await Call(new Dict { { "type", "config/entity_registry/list_for_display" } }).ConfigureAwait(false);
            var r = new Dictionary<string, string>();
            minor = new HashSet<string>(Rows(all["entities"]).Where(e => e.ContainsKey("ec") && e["ec"] != null || e.ContainsKey("hb") && true.Equals(e["hb"])).Select(e => Str(e, "ei")));
            foreach (Dict e in Rows(all["entities"]))
            {
                string area = Str(e, "ai"), device = Str(e, "di"), name;
                if (area == null && device != null) devices.TryGetValue(device, out area);
                if (area != null && names.TryGetValue(area, out name)) r[Full(Str(e, "ei"))] = place + name;
            }
            return rooms = r;
        }

        // Meldet dieses Geraet auch bei Home Assistant ab
        public static async Task Revoke(string url, string refresh)
        {
            var form = new Dictionary<string, string> { { "token", refresh } };
            using (HttpResponseMessage r = await Http.PostAsync(url + "/auth/revoke", new FormUrlEncodedContent(form)).ConfigureAwait(false))
                r.EnsureSuccessStatusCode();
        }

        static async Task<string> Refresh(string url, string refresh, CancellationToken ct)
        {
            Dict d = await Token(url, new Dictionary<string, string> {
                { "grant_type", "refresh_token" }, { "refresh_token", refresh }, { "client_id", Login.ClientId } }, ct).ConfigureAwait(false);
            return (string)d["access_token"];
        }

        public static async Task<Dict> Token(string url, Dictionary<string, string> form, CancellationToken ct)
        {
            using (HttpResponseMessage r = await Http.PostAsync(url + "/auth/token", new FormUrlEncodedContent(form), ct).ConfigureAwait(false))
            {
                int code = (int)r.StatusCode;
                if (code == 400 || code == 401 || code == 403) throw new AuthException(L.T("Anmeldung abgelaufen oder widerrufen – bitte neu anmelden."));
                r.EnsureSuccessStatusCode();
                return Json().Deserialize<Dict>(await r.Content.ReadAsStringAsync().ConfigureAwait(false));
            }
        }
    }
}
