using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace HaTaskbar
{
    public class Item
    {
        public string Entity { get; set; }
        public string Name { get; set; }
        public bool Bar { get; set; }            // true = in der Taskleiste, sonst nur im Aufklappfenster
        public bool HidePanel { get; set; }      // im Aufklappfenster weglassen
        public string Icon { get; set; }         // Schluessel aus Format.Icons
        public string Color { get; set; }        // Schluessel aus Format.Colors, leer = Standard
        public string Attribute { get; set; }    // statt des Zustands dieses Attribut zeigen
        public int? Decimals { get; set; }       // leer = automatisch
        public string Unit { get; set; }         // leer = Einheit aus Home Assistant
        public bool HideUnit { get; set; }
        public double? WarnAbove { get; set; }
        public double? WarnBelow { get; set; }
        public string WarnState { get; set; }    // z. B. "on" oder "Offen"
        public string WarnColor { get; set; }    // leer = wie Config.WarnColor
        public double? AlarmAbove { get; set; }  // zweite Stufe, unabhaengig von der Warnung
        public double? AlarmBelow { get; set; }
        public string AlarmState { get; set; }
        public string AlarmColor { get; set; }
        public bool AlarmQuiet { get; set; }     // kein Hinweis bei Alarm
        public bool OnlyWarn { get; set; }       // in der Leiste nur bei Warnung oder Alarm zeigen
        public bool Rotate { get; set; }         // teilt sich in der Leiste einen Platz mit anderen
        public bool HideChart { get; set; }
        public string ChartColor { get; set; }   // leer = wie Farbe des Werts, sonst wie Config.ChartColor
        public string Trigger { get; set; }      // nur Kamera: Entitaet, die das Bild einblendet
        public bool Notify { get; set; }         // Hinweis ueber der Taskleiste bei Warnung
        public string Group { get; set; }        // Name aus Config.Groups, leer = ohne Ueberschrift
        public bool Tap { get; set; }            // Klick in der Leiste schaltet, statt das Fenster zu oeffnen
    }

    // Ueberschrift im Aufklappfenster
    public class Group
    {
        public string Name { get; set; }
        public bool Closed { get; set; }
    }

    // Darf Home Assistant ueber den Namen starten
    public class PcProgram
    {
        public string Name { get; set; }
        public string Path { get; set; }  // Programm, Verknuepfung oder Datei
    }

    // Die geerbten Angaben (Adresse, Anmeldung) gehoeren zum ersten Home Assistant
    public class Config : Home
    {
        public List<Home> More { get; set; }     // weitere Systeme, z. B. in der Ferienwohnung
        public string Language { get; set; }     // "de" | "en", leer = wie Windows
        public bool NoUpdateCheck { get; set; }
        public string UpdateSeen { get; set; }   // diese neue Version wurde schon gemeldet
        public string Side { get; set; }         // "left" | "right"
        public string Screen { get; set; }       // leer = Hauptbildschirm, "all" oder die Nummer eines weiteren (SideBar.Id)
        public string Size { get; set; }         // "s" | "m" | "l"
        public string Spacing { get; set; }      // "s" | "m" | "l"
        public bool HideLabels { get; set; }
        public bool Separators { get; set; }
        public bool Backdrop { get; set; }
        public string Click { get; set; }        // "panel" | "ha"
        public string StartPath { get; set; }    // Seite in HA, z. B. /lovelace/0
        public bool KeepFullscreen { get; set; }
        public int RotateSeconds { get; set; }
        public string PanelWidth { get; set; }   // "s" | "m" | "l"
        public int? Chart { get; set; }          // Stunden, 0 = aus
        public string ChartColor { get; set; }   // Schluessel aus Format.Colors oder "#RRGGBB"
        public string WarnColor { get; set; }    // ebenso, leer = Orange passend zum Design
        public string AlarmColor { get; set; }   // ebenso, leer = Rot passend zum Design
        public int AlarmSeconds { get; set; }    // Anzeigedauer bei Alarm, 0 = bis zum Anklicken
        public bool AlarmSilent { get; set; }
        public string BigChart { get; set; }     // beim Drueberfahren: "off" | "s" | "m" | "l"
        public int? ChartDelay { get; set; }     // Millisekunden bis zur grossen Kurve
        public int? MessageSeconds { get; set; } // Anzeigedauer von Hinweisen und Nachrichten, 0 = bis zum Anklicken
        public int? ButtonSeconds { get; set; }  // dasselbe fuer Nachrichten mit Knoepfen
        public int CameraWidth { get; set; }
        public double? CameraX { get; set; }     // vom Benutzer gewaehlter Platz, leer = unten rechts
        public double? CameraY { get; set; }
        public bool QuietMeeting { get; set; }   // nicht stoeren, solange Mikrofon oder Kamera benutzt werden
        public bool Energy { get; set; }         // Energiebild im Aufklappfenster
        public List<string> EnergySolar { get; set; }   // Leistung in W oder kW
        public List<string> EnergyGrid { get; set; }    // Bezug, negativ = Einspeisung
        public List<string> EnergyExport { get; set; }  // eigener Messwert fuer die Einspeisung, sonst leer
        public bool CameraLive { get; set; }     // Video statt einzelner Bilder
        public int CameraRefresh { get; set; }   // Sekunden zwischen zwei Bildern
        public int CameraSeconds { get; set; }   // Anzeigedauer nach einem Ausloeser
        public List<Hotkey> Hotkeys { get; set; }
        public bool SearchKey { get; set; }      // das Kuerzel der Schnellsuche wurde schon einmal angelegt
        public List<Group> Groups { get; set; }  // in der Reihenfolge des Aufklappfensters
        public bool PcEnabled { get; set; }
        public int PcIdleMinutes { get; set; }
        public List<string> PcGroups { get; set; }  // Schluessel aus PcSensors.Groups
        public int PcSeconds { get; set; }       // Abstand fuer Messwerte wie Auslastung
        public List<string> PcKnown { get; set; }   // in Home Assistant angelegt und eingeschaltet
        public bool PcNoMessages { get; set; }
        public bool PcSilent { get; set; }       // Nachrichten ohne Ton
        public bool PcCommands { get; set; }     // Sperren, Energiesparen usw. aus Home Assistant erlauben
        public List<PcProgram> PcPrograms { get; set; }
        public bool PcPush { get; set; }         // in Home Assistant als Empfaenger von Nachrichten eingetragen
        public string PcId { get; set; }
        public string PcHook { get; set; }       // DPAPI-verschluesselt, wirkt wie ein Passwort fuer dieses Geraet
        public List<Item> Items { get; set; }

        [ScriptIgnore] public int ChartHours { get { return Chart ?? 24; } }

        [ScriptIgnore] public IEnumerable<Home> Homes { get { return new Home[] { this }.Concat(More); } }

        // Alles, was bei diesem System abonniert werden muss
        public string[] IdsOf(Home h)
        {
            return Items.Select(i => i.Entity).Concat(Items.Select(i => i.Trigger)).Concat(Energy ? Powers.SelectMany(l => l) : new string[0]).Where(x => !string.IsNullOrEmpty(x) && Hub.HomeId(x) == h.Id)
                .Select(Hub.Plain).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();
        }

        [ScriptIgnore] public List<string>[] Powers { get { return new[] { EnergySolar, EnergyGrid, EnergyExport }; } }

        public Home AddHome()
        {
            // Zufaellig statt fortlaufend: sonst meinte eine Sicherung von einem anderen PC womoeglich ein anderes System
            var h = new Home { Id = Guid.NewGuid().ToString("N").Substring(0, 6), Name = L.T("System {0}", More.Count + 2) };
            More.Add(h);
            return h;
        }

        public void Remove(Home h)
        {
            More.Remove(h);
            Items.RemoveAll(i => Hub.HomeId(i.Entity) == h.Id);
            foreach (List<string> l in Powers) l.RemoveAll(id => Hub.HomeId(id) == h.Id);
            foreach (Item i in Items) if (i.Trigger != null && Hub.HomeId(i.Trigger) == h.Id) i.Trigger = null;
            foreach (Hotkey k in Hotkeys) if (k.Entity != null && Hub.HomeId(k.Entity) == h.Id) k.Entity = k.Name = null;
            Groups.RemoveAll(g => g.Name == h.Name && Items.All(i => i.Group != g.Name));  // die beim Hinzufuegen angelegte
        }

        [ScriptIgnore] public string FilePath;

        public static Config Load(string path)
        {
            Config c = null;
            if (File.Exists(path))
                c = new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(path, Encoding.UTF8));
            if (c == null) c = new Config();
            c.Repair();
            c.FilePath = path;
            return c;
        }

        // Fehlende oder unsinnige Angaben durch Standardwerte ersetzen
        void Repair()
        {
            Config c = this;
            if (c.Url == null) c.Url = "http://homeassistant.local:8123";
            c.Id = null;
            if (c.More == null) c.More = new List<Home>();
            c.More.RemoveAll(h => h == null || h.Id == null || !System.Text.RegularExpressions.Regex.IsMatch(h.Id, "^[a-z0-9]{1,12}$"));
            c.More = c.More.GroupBy(h => h.Id).Select(h => h.First()).ToList();
            foreach (Home h in c.More)
            {
                h.Url = NormalizeUrl(h.Url);
                h.Url2 = NormalizeUrl(h.Url2);
                if (h.Url == null) h.Secret = null;
            }
            if (c.Language != "de" && c.Language != "en") c.Language = null;
            if (c.Side != "right") c.Side = "left";
            if (c.Screen == "") c.Screen = null;
            if (c.Size != "s" && c.Size != "l") c.Size = "m";
            if (c.Spacing != "s" && c.Spacing != "l") c.Spacing = "m";
            if (c.Click != "ha") c.Click = "panel";
            if (c.PanelWidth != "s" && c.PanelWidth != "l") c.PanelWidth = "m";
            if (c.BigChart != "off" && c.BigChart != "s" && c.BigChart != "l") c.BigChart = "m";
            if (c.ChartDelay == null || c.ChartDelay < 0 || c.ChartDelay > 10000) c.ChartDelay = 250;
            if (c.MessageSeconds == null || c.MessageSeconds < 0) c.MessageSeconds = 15;
            if (c.ButtonSeconds == null || c.ButtonSeconds < 0) c.ButtonSeconds = 60;
            if (c.AlarmSeconds < 0) c.AlarmSeconds = 0;
            if (c.RotateSeconds < 1) c.RotateSeconds = 5;
            if (c.CameraWidth < 200) c.CameraWidth = 480;
            if (c.CameraRefresh < 1) c.CameraRefresh = 2;
            if (c.CameraSeconds < 1) c.CameraSeconds = 20;
            if (c.PcIdleMinutes < 1) c.PcIdleMinutes = 5;
            if (c.PcSeconds < 10) c.PcSeconds = 60;
            if (c.PcGroups == null) c.PcGroups = PcSensors.Standard.ToList();
            if (c.PcKnown == null) c.PcKnown = new List<string>();
            if (c.PcPrograms == null) c.PcPrograms = new List<PcProgram>();
            c.PcPrograms.RemoveAll(x => x == null || string.IsNullOrEmpty(x.Path));
            if (c.Hotkeys == null) c.Hotkeys = new List<Hotkey> { new Hotkey { Mods = 3, Vk = 0x48, Action = "panel" } };  // Strg+Alt+H
            if (c.EnergySolar == null) c.EnergySolar = new List<string>();
            if (c.EnergyGrid == null) c.EnergyGrid = new List<string>();
            if (c.EnergyExport == null) c.EnergyExport = new List<string>();
            foreach (List<string> l in c.Powers) l.RemoveAll(string.IsNullOrEmpty);
            if (c.Items == null) c.Items = new List<Item>();
            c.Items.RemoveAll(delegate(Item i) { return i == null || string.IsNullOrEmpty(i.Entity); });
            c.Hotkeys.RemoveAll(delegate(Hotkey k) { return k == null; });
            if (!c.SearchKey)  // neu oder aus einer aelteren Version: Strg+Alt+S, wenn noch frei
            {
                c.SearchKey = true;
                if (!c.Hotkeys.Any(k => k.Action == "search" || (k.Mods == 3 && k.Vk == 0x53)))
                    c.Hotkeys.Add(new Hotkey { Mods = 3, Vk = 0x53, Action = "search" });
            }
            if (c.Groups == null) c.Groups = new List<Group>();
            c.Groups.RemoveAll(g => g == null || string.IsNullOrWhiteSpace(g.Name));
            c.Groups = c.Groups.GroupBy(g => g.Name).Select(g => g.First()).ToList();
            foreach (Item i in c.Items) c.PutInto(i, i.Group);
        }

        // Legt die Gruppe bei Bedarf an. Leer = keine Gruppe.
        public void PutInto(Item i, string group)
        {
            i.Group = string.IsNullOrWhiteSpace(group) ? null : group.Trim();
            if (i.Group != null && Groups.All(g => g.Name != i.Group)) Groups.Add(new Group { Name = i.Group });
        }

        // ---------- Sichern und Wiederherstellen ----------

        // Gehoert zu diesem PC und dieser Anmeldung, kommt nie in eine Sicherung und wird nie daraus uebernommen
        static readonly string[] Private = { "Id", "Secret", "More", "PcHook", "PcId", "PcEnabled", "PcKnown", "PcCommands", "PcPrograms", "PcPush", "UpdateSeen" };

        static IEnumerable<System.Reflection.PropertyInfo> Shared()
        {
            return typeof(Config).GetProperties().Where(p => p.CanWrite && !Private.Contains(p.Name));
        }

        public void Export(string path)
        {
            var d = new Dictionary<string, object> { { "Sicherung", "HA Taskbar" } };
            foreach (var p in Shared()) d[p.Name] = p.GetValue(this, null);
            d["More"] = More.Select(h => new Home { Id = h.Id, Name = h.Name, Url = h.Url, Url2 = h.Url2 }).ToList();
            File.WriteAllText(path, new JavaScriptSerializer().Serialize(d), new UTF8Encoding(false));
        }

        // Liest eine Sicherung, ohne etwas zu aendern
        public static Config ReadBackup(string path)
        {
            string no = L.T("Das ist keine Sicherung von HA Taskbar.");
            if (new FileInfo(path).Length > 1000000) throw new InvalidDataException(no);
            string text = File.ReadAllText(path, Encoding.UTF8);
            try
            {
                var d = new JavaScriptSerializer().DeserializeObject(text) as Dictionary<string, object>;
                if (d == null || !d.ContainsKey("Items") || !d.ContainsKey("Side")) throw new InvalidDataException(no);
                Config c = new JavaScriptSerializer().Deserialize<Config>(text);
                c.Repair();
                return c;
            }
            catch (ArgumentException) { throw new InvalidDataException(no); }
            catch (InvalidOperationException) { throw new InvalidDataException(no); }
            catch (FormatException) { throw new InvalidDataException(no); }
        }

        public void Restore(Config from)
        {
            // Die Anmeldung gilt nur fuer die jetzige Adresse: mit Anmeldung bleibt diese stehen
            string keep = Secret != null ? Url : NormalizeUrl(from.Url) ?? Url, keep2 = Secret != null ? Url2 : NormalizeUrl(from.Url2);
            if (from.Language == null) from.Language = Language;  // Sicherung aus der Zeit vor der Sprachwahl
            foreach (var p in Shared()) p.SetValue(this, p.GetValue(from, null), null);
            L.Use(Language);
            Url = keep;
            Url2 = keep2;
            // Ebenso bei weiteren Systemen: angemeldete bleiben, wie sie sind, auch wenn die Sicherung sie nicht kennt
            More = More.Where(h => h.Secret != null).ToList();
            foreach (Home h in from.More)
            {
                Home mine = More.FirstOrDefault(x => x.Id == h.Id);
                if (mine != null) mine.Name = h.Name;
                else More.Add(new Home { Id = h.Id, Name = h.Name, Url = h.Url, Url2 = h.Url2 });
            }
        }

        DispatcherTimer again;
        int failed;

        // Die Datei kann kurz gesperrt sein (Virenscanner, Datensicherung): dann spaeter noch einmal, statt abzustuerzen
        public void Save()
        {
            string why = null;
            try { Write(); }
            catch (IOException e) { why = e.Message; }
            catch (UnauthorizedAccessException e) { why = e.Message; }
            if (again != null) again.Stop();
            if (why == null) { failed = 0; return; }
            if (++failed == 10) App.Me.Notifier.Show(L.T("Einstellungen nicht gespeichert"), why + L.T(" Die App versucht es weiter."));
            if (again == null)
            {
                again = new DispatcherTimer();
                again.Tick += delegate { Save(); };
            }
            again.Interval = TimeSpan.FromSeconds(failed < 10 ? 1 : 30);
            again.Start();
        }

        // Beim Beenden: was noch nicht gespeichert werden konnte
        public void LastChance()
        {
            if (failed == 0) return;
            try { Write(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void Write()
        {
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false));
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
            else File.Move(tmp, FilePath);
        }

        public static string Protect(string plain)
        {
            return plain == null ? null : Convert.ToBase64String(
                ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser));
        }

        public static string Unprotect(string coded)
        {
            if (string.IsNullOrEmpty(coded)) return null;
            try
            {
                return Encoding.UTF8.GetString(
                    ProtectedData.Unprotect(Convert.FromBase64String(coded), null, DataProtectionScope.CurrentUser));
            }
            catch (CryptographicException) { return null; }  // andere(r) Benutzer/PC: neu anmelden
            catch (FormatException) { return null; }
        }

        // Adresse im eigenen Netz? Nur dort ist http ueblich.
        public static bool IsLocal(string url)
        {
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return false;
            if (u.IsLoopback || u.HostNameType == UriHostNameType.Dns && (!u.Host.Contains(".") || new[] { ".local", ".lan", ".home", ".internal", ".home.arpa", ".fritz.box" }.Any(e => u.Host.EndsWith(e, StringComparison.OrdinalIgnoreCase)))) return true;
            System.Net.IPAddress ip;
            if (!System.Net.IPAddress.TryParse(u.Host.Trim('[', ']'), out ip)) return false;
            byte[] b = ip.GetAddressBytes();
            return b.Length == 16 ? ip.IsIPv6LinkLocal || (b[0] & 0xfe) == 0xfc
                : b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && (b[1] & 0xf0) == 16 || b[0] == 169 && b[1] == 254;
        }

        // Liefert die bereinigte Basis-URL oder null, wenn sie ungueltig ist. Ohne Angabe gilt im eigenen Netz http, sonst https.
        public static string NormalizeUrl(string s)
        {
            s = (s ?? "").Trim().TrimEnd('/');
            if (s.Length > 0 && s.IndexOf("://", StringComparison.Ordinal) < 0) s = (IsLocal("http://" + s) ? "http://" : "https://") + s;
            Uri u;
            if (!Uri.TryCreate(s, UriKind.Absolute, out u)) return null;
            if (u.Scheme != "http" && u.Scheme != "https") return null;
            return u.GetLeftPart(UriPartial.Authority);
        }
    }
}
