using System;
using System.Collections.Generic;
using System.Linq;

namespace HaTaskbar
{
    // Was ein einzelner Klick in der Leiste oder Enter in der Schnellsuche mit einem Geraet macht.
    // Immer gezielt (einschalten, schliessen ...), nie "umschalten": es geschieht, was dabeisteht.
    public class Deed
    {
        static readonly string[] Switches = { "light", "switch", "input_boolean", "fan", "humidifier", "siren", "group" };
        static readonly string[] Buttons = { "scene", "script", "button", "input_button" };
        static readonly string[] Others = { "cover", "lock", "media_player", "vacuum" };

        public string Text, Domain, Service;
        public string Question;  // null = ohne Rueckfrage

        public static bool Possible(string entity)
        {
            string d = entity.Split('.')[0];
            return Switches.Contains(d) || Buttons.Contains(d) || Others.Contains(d);
        }

        // null = gerade nichts zu tun
        public static Deed For(string entity, EntityState s)
        {
            string d = entity.Split('.')[0];
            if (s == null || s.State == "unavailable") return null;
            string now = s.State, kind = s.A("device_class");
            if (Buttons.Contains(d))
                return new Deed
                {
                    Text = L.T("Ausführen"), Domain = d, Service = HaClient.Trigger(d),
                    Question = d == "button" && (kind == "restart" || kind == "update") ? L.T("Wirklich ausführen?") : null
                };
            if (now == "unknown") return null;
            if (Switches.Contains(d))
                return new Deed { Text = now == "on" ? L.T("Ausschalten") : L.T("Einschalten"), Domain = d == "group" ? "homeassistant" : d, Service = now == "on" ? "turn_off" : "turn_on" };
            if (d == "lock")
                return now == "locked" ? new Deed { Text = L.T("Aufschließen"), Domain = d, Service = "unlock", Question = L.T("Wirklich aufschließen?") }
                    : now == "unlocked" ? new Deed { Text = L.T("Abschließen"), Domain = d, Service = "lock" } : null;
            if (d == "cover")
            {
                if (now == "opening" || now == "closing") return s.Can(8) ? new Deed { Text = L.T("Anhalten"), Domain = d, Service = "stop_cover" } : null;
                if (now == "open") return s.Can(2) ? new Deed { Text = L.T("Schließen"), Domain = d, Service = "close_cover" } : null;
                bool way = kind == "garage" || kind == "gate" || kind == "door";  // wie ein Schloss: hier kaeme jemand herein
                return now == "closed" && s.Can(1) ? new Deed { Text = L.T("Öffnen"), Domain = d, Service = "open_cover", Question = way ? L.T("Wirklich öffnen?") : null } : null;
            }
            if (d == "media_player")
            {
                if (now == "playing") return s.Can(1) ? new Deed { Text = L.T("Pause"), Domain = d, Service = "media_pause" } : s.Can(4096) ? new Deed { Text = L.T("Anhalten"), Domain = d, Service = "media_stop" } : null;
                if (now == "off" || now == "standby") return s.Can(128) ? new Deed { Text = L.T("Einschalten"), Domain = d, Service = "turn_on" } : null;
                return s.Can(16384) ? new Deed { Text = L.T("Abspielen"), Domain = d, Service = "media_play" } : null;
            }
            if (d == "vacuum")
                return now != "cleaning" ? (s.Can(8192) ? new Deed { Text = L.T("Starten"), Domain = d, Service = "start" } : null)
                    : s.Can(16) ? new Deed { Text = L.T("Zur Ladestation"), Domain = d, Service = "return_to_base" } : null;
            return null;
        }

        public async void Run(string entity, string name)
        {
            string err = null;
            try { await App.Me.Hub.CallService(Domain, Service, entity, null); }
            catch (Exception e) { err = e.Message; }
            if (err != null) App.Me.Notifier.Show(name, L.T("Nicht ausgeführt: ") + err);
        }
    }

    // Rueckfrage: erst die zweite Bestaetigung gilt. Nicht sofort (Doppelklick) und nicht zu spaet.
    public class Ask
    {
        public const int Seconds = 5;
        string entity;
        DateTime since;

        public bool Open(string id) { return entity == id && DateTime.UtcNow - since < TimeSpan.FromSeconds(Seconds); }

        public bool Confirmed(string id)
        {
            if (!Open(id)) { entity = id; since = DateTime.UtcNow; return false; }
            if (DateTime.UtcNow - since < TimeSpan.FromMilliseconds(600)) return false;
            entity = null;
            return true;
        }

        public void Forget() { entity = null; }
    }
}
