using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Win32;

namespace HaTaskbar
{
    using Dict = Dictionary<string, object>;

    // Meldet diesen PC als Geraet an Home Assistant, ueber dieselbe Schnittstelle wie die Handy-App (mobile_app).
    // Immer dabei: benutzt, gesperrt, Akkustand und Laden. Alles andere waehlt der Benutzer in Gruppen (PcSensors).
    public class PcStatus
    {
        readonly Config cfg;
        readonly HaClient client;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        Dictionary<string, object> sent = new Dictionary<string, object>();
        readonly PcSensors sensors = new PcSensors();
        readonly HashSet<string> registered = new HashSet<string>();  // seit dem Start angemeldet
        bool locked, busy, asleep, stopped;
        DateTime nextSlow = DateTime.MinValue;
        DateTime retry = DateTime.MinValue;
        readonly PcInbox inbox;
        object channel, failed;   // Verbindung, ueber die Nachrichten kommen | auf der es nicht ging
        Action closeChannel;
        DateTime channelRetry;
        string channelError;
        public bool Locked { get { return locked; } }
        public IntPtr Window { get { return sensors.Handle; } }
        public string Message = "";
        public event Action Changed;

        public PcStatus(Config cfg, HaClient client)
        {
            this.cfg = cfg;
            this.client = client;
            inbox = new PcInbox(cfg, Fire);
            timer.Tick += delegate { Tick(); };
            SystemEvents.SessionSwitch += OnSession;
            SystemEvents.PowerModeChanged += OnPower;
            timer.Start();
        }

        void OnSession(object s, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock) locked = true;
            else if (e.Reason == SessionSwitchReason.SessionUnlock) locked = false;
            else return;
            timer.Dispatcher.BeginInvoke(new Action(Tick));  // sofort melden, nicht erst beim naechsten Takt
        }

        void OnPower(object s, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend) { asleep = true; SayInactive(2000); }
            if (e.Mode == PowerModes.Resume) { asleep = false; sent = new Dictionary<string, object>(); nextSlow = DateTime.MinValue; channel = null; }
        }

        public void Stop()
        {
            if (stopped) return;
            stopped = asleep = true;  // ein laufender Takt meldet danach nichts mehr
            timer.Stop();
            SystemEvents.SessionSwitch -= OnSession;
            SystemEvents.PowerModeChanged -= OnPower;
            SayInactive(4000);  // nach 5 Sekunden gilt die App beim Herunterfahren als haengend
            sensors.Stop();
        }

        // Was ein ausgeschalteter PC meldet, null heisst unbekannt. Speicherplatz, Akku und Neustart stimmen auch dann noch.
        static readonly Dictionary<string, object> Off = new Dictionary<string, object> {
            { "aktiv", false }, { "mikrofon", false }, { "kamera", false }, { "bildschirm", false }, { "vollbild", false },
            { "cpu", 0 }, { "ram", 0 }, { "download", 0 }, { "upload", 0 },
            { "programm", null }, { "lautstaerke", null }, { "stumm", null }, { "gesperrt", null }, { "laedt", null } };

        // Beim Beenden, Herunterfahren und Energiesparen: keine alten Werte stehen lassen
        void SayInactive(int wait)
        {
            string hook = cfg.PcEnabled ? Config.Unprotect(cfg.PcHook) : null;
            if (hook == null || !registered.Contains("aktiv")) return;
            string url = client.Address;
            var msg = PcSensors.Update(Off.Where(kv => registered.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value));
            try { Task.Run(() => Post(url, hook, msg)).Wait(wait); }
            catch (AggregateException) { }
        }

        static Task<Dict> Post(string url, string hook, Dict msg) { return HaClient.PostJson(url + "/api/webhook/" + hook, msg, null); }

        void Say(string s)
        {
            if (Message == s) return;
            Message = s;
            if (Changed != null) Changed();
        }

        // Nach dem Umschalten in den Einstellungen oder einer neuen Anmeldung
        public void Reset()
        {
            registered.Clear();
            CloseChannel();
            retry = nextSlow = DateTime.MinValue;
            sent = new Dictionary<string, object>();
            Say("");
        }

        async void Tick()
        {
            if (busy || asleep || !cfg.PcEnabled || client.Status != Link.Online || DateTime.UtcNow < retry) return;
            busy = true;
            try
            {
                string server = cfg.Url, url = client.Address, hook = Config.Unprotect(cfg.PcHook);
                if (hook == null)
                {
                    hook = await Register(url);
                    if (cfg.Url != server || !cfg.PcEnabled) return;
                    cfg.PcHook = Config.Protect(hook);
                    cfg.Save();
                }
                await Listen(server, url, hook);
                string[] groups = cfg.PcGroups.ToArray();
                bool slow = DateTime.UtcNow >= nextSlow;
                if (slow) nextSlow = DateTime.UtcNow.AddSeconds(cfg.PcSeconds);  // vor dem Warten: Refresh darf es zuruecksetzen
                var now = Read();
                foreach (var kv in await Task.Run(() => sensors.Read(groups, slow))) now[kv.Key] = kv.Value;
                if (asleep) return;
                var last = sent;  // Aufwachen und Umschalten legen eine neue Liste an, diese hier ist dann hinfaellig

                foreach (var kv in now.Where(x => !registered.Contains(x.Key)).ToList())
                {
                    // Neu oder wieder eingeschaltet: aktivieren. Sonst gilt, was in Home Assistant eingestellt ist.
                    bool known = cfg.PcKnown.Contains(kv.Key);
                    await Post(url, hook, PcSensors.Describe(kv.Key, kv.Value, known ? (bool?)null : false));
                    registered.Add(kv.Key);
                    last[kv.Key] = kv.Value;
                    if (!known) { cfg.PcKnown.Add(kv.Key); cfg.Save(); }
                }
                // Abgewaehlt: in Home Assistant deaktivieren, statt einen alten Wert stehen zu lassen
                foreach (string id in cfg.PcKnown.ToList())
                {
                    string g = PcSensors.GroupOf(id);
                    if (g == null || groups.Contains(g)) continue;
                    if (g != "") await Post(url, hook, PcSensors.Describe(id, null, true));
                    registered.Remove(id);
                    last.Remove(id);
                    cfg.PcKnown.Remove(id);
                    cfg.Save();
                }
                var diff = now.Where(kv => !last.ContainsKey(kv.Key) || !Equals(last[kv.Key], kv.Value)).ToDictionary(k => k.Key, k => k.Value);
                if (diff.Count > 0 && !asleep)
                {
                    await Post(url, hook, PcSensors.Update(diff));
                    foreach (var kv in diff) last[kv.Key] = kv.Value;
                }
                Say(L.T("Verbunden als Gerät „{0}“", Environment.MachineName) +
                    (channelError == null ? "" : L.T(". Nachrichten kommen nicht an: ") + channelError));
            }
            catch (HttpStatusException e)
            {
                if (e.Code == HttpStatusCode.Gone)  // Geraet wurde in Home Assistant geloescht: nicht ungefragt neu anlegen
                {
                    cfg.PcHook = null;
                    cfg.PcEnabled = false;
                    cfg.PcKnown.Clear();
                    cfg.PcPush = false;
                    cfg.Save();
                    Reset();
                    Say(L.T("Das Gerät wurde in Home Assistant gelöscht. Zum Neuanlegen wieder einschalten."));
                }
                else Fail(e.Code == HttpStatusCode.NotFound ? L.T("In Home Assistant fehlt die Integration „Mobile App“.") : e.Message);
            }
            catch (Exception e) { Fail(e.GetBaseException().Message); }
            finally { busy = false; }
        }

        // Nach einer Aenderung der Auswahl gleich alles lesen
        public void Refresh()
        {
            nextSlow = DateTime.MinValue;
            Tick();
        }

        void Fail(string why)
        {
            retry = DateTime.UtcNow.AddSeconds(30);
            nextSlow = DateTime.MinValue;
            Say(L.T("Nicht gemeldet: ") + why);
        }

        // ---------- Nachrichten und Befehle aus Home Assistant ----------

        bool WantPush { get { return !cfg.PcNoMessages || cfg.PcCommands; } }

        // Es zaehlt, ob der Eintrag da ist, nicht sein Wert
        Dict PushData() { return WantPush ? new Dict { { "push_websocket_channel", true } } : new Dict(); }

        static string Version { get { return typeof(App).Assembly.GetName().Version.ToString(2); } }

        async Task Listen(string server, string url, string hook)
        {
            bool want = WantPush;
            if (cfg.PcPush != want)  // legt die Aktion notify.mobile_app_... an oder entfernt sie
            {
                await Post(url, hook, new Dict { { "type", "update_registration" }, { "data", new Dict {
                    { "app_data", PushData() }, { "app_version", Version }, { "device_name", Environment.MachineName },
                    { "manufacturer", "Microsoft" }, { "model", "Windows-PC" }, { "os_version", Environment.OSVersion.Version.ToString() } } } });
                cfg.PcPush = want;
                cfg.Save();
            }
            if (!want) { CloseChannel(); return; }
            object now = client.Connection;
            if (now == null || now == channel || (now == failed && DateTime.UtcNow < channelRetry)) return;
            try
            {
                Action close = await client.Subscribe(new Dict { { "type", "mobile_app/push_notification_channel" },
                    { "webhook_id", hook }, { "support_confirm", true } }, m => Arrived(hook, m));
                if (!cfg.PcEnabled || cfg.Url != server) { close(); return; }
                channel = now;
                closeChannel = close;
                channelError = null;
            }
            catch (Exception e)  // die Sensoren laufen trotzdem weiter
            {
                failed = now;
                channelRetry = DateTime.UtcNow.AddSeconds(60);
                channelError = e.GetBaseException().Message;
            }
        }

        void CloseChannel()
        {
            if (channel != null && channel == client.Connection && closeChannel != null) closeChannel();
            channel = failed = null;
            closeChannel = null;
            channelError = null;
        }

        // Empfangs-Thread: sofort bestaetigen, sonst schliesst Home Assistant den Kanal nach zehn Sekunden
        async void Arrived(string hook, Dict m)
        {
            DispatcherOperation shown = timer.Dispatcher.BeginInvoke(new Action(delegate { if (cfg.PcEnabled) inbox.Receive(m); }));
            object id;
            if (!m.TryGetValue("hass_confirm_id", out id)) return;
            object on = client.Connection;
            try
            {
                await client.Call(new Dict { { "type", "mobile_app/push_notification_confirm" }, { "webhook_id", hook }, { "confirm_id", id } }).ConfigureAwait(false);
            }
            catch (Exception)  // Kanal ist dort schon zu: beim naechsten Takt neu oeffnen
            {
                DispatcherOperation reset = timer.Dispatcher.BeginInvoke(new Action(delegate { if (channel == on) channel = null; }));
            }
        }

        Task Fire(string type, Dict data)
        {
            string hook = Config.Unprotect(cfg.PcHook);
            if (hook == null) throw new InvalidOperationException(L.T("Der PC ist nicht angemeldet."));
            return Post(client.Address, hook, new Dict { { "type", "fire_event" },
                { "data", new Dict { { "event_type", type }, { "event_data", data } } } });
        }

        async Task<string> Register(string url)
        {
            bool push = WantPush;
            if (cfg.PcId == null) cfg.PcId = Guid.NewGuid().ToString("N");
            string token = await client.AccessToken();
            Dict r = await HaClient.PostJson(url + "/api/mobile_app/registrations", new Dict {
                { "device_id", cfg.PcId }, { "app_id", "ha_taskleiste" /* alter Name: daran erkennt Home Assistant das Geraet wieder */ }, { "app_name", "HA Taskbar" }, { "app_version", Version },
                { "device_name", Environment.MachineName }, { "manufacturer", "Microsoft" }, { "model", "Windows-PC" },
                { "os_name", "Windows" }, { "os_version", Environment.OSVersion.Version.ToString() },
                { "supports_encryption", false }, { "app_data", PushData() } }, token);
            cfg.PcPush = push;
            return (string)r["webhook_id"];
        }

        Dictionary<string, object> Read()
        {
            var r = new Dictionary<string, object>();
            r["aktiv"] = !locked && Native.IdleSeconds() < cfg.PcIdleMinutes * 60;
            r["gesperrt"] = locked;
            Native.POWERSTATUS p;
            if (Native.GetSystemPowerStatus(out p) && (p.BatteryFlag & 128) == 0 && p.BatteryPercent <= 100)  // 128: kein Akku
            {
                r["akku"] = (int)p.BatteryPercent;
                r["laedt"] = (p.BatteryFlag & 8) != 0 && p.BatteryFlag != 255;
            }
            return r;
        }
    }
}
