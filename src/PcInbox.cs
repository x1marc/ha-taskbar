using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace HaTaskbar
{
    using Dict = Dictionary<string, object>;

    // Verarbeitet, was Home Assistant ueber notify.mobile_app_... schickt: Nachrichten und Befehle (Text "command_...").
    // Die Angaben unter data heissen wie bei der Handy-App, soweit es sie dort gibt.
    public class PcInbox
    {
        const string Own = "\u0001";  // eigene Karten: kein Tag aus Home Assistant kann so beginnen
        readonly Config cfg;
        readonly Func<string, Dict, Task> fire;  // Ereignis an Home Assistant senden

        public PcInbox(Config cfg, Func<string, Dict, Task> fire)
        {
            this.cfg = cfg;
            this.fire = fire;
        }

        public void Receive(Dict m)
        {
            string text = Str(m, "message", 2000) ?? "";
            object o;
            Dict data = (m.TryGetValue("data", out o) ? o as Dict : null) ?? new Dict();
            string word = text.Trim();
            try
            {
                if (word.StartsWith("command_", StringComparison.Ordinal)) Command(word, data);
                else if (cfg.PcNoMessages) return;
                else if (word == "clear_notification") Stack.Remove(Tag(data));
                else Show(Str(m, "title", 200), text, data);
            }
            catch (Exception e) { Hint(L.T("„{0}“ nicht ausgeführt: {1}", Cut(word, 60), e.GetBaseException().Message)); }
        }

        static Messages Stack { get { return App.Me.Notifier.Stack; } }
        static void Hint(string s) { App.Me.Notifier.Show(L.T("Von Home Assistant"), s); }

        static string Tag(Dict data)
        {
            string t = Str(data, "tag", 200);
            return t == null ? null : t.Replace(Own, "");
        }

        // ---------- Nachrichten ----------

        void Show(string title, string text, Dict data)
        {
            var c = new Card
            {
                Tag = Tag(data), Title = title, Text = text,
                Link = Link(Str(data, "url", 2000) ?? Str(data, "clickAction", 2000)),
                Always = Str(data, "importance", 20) == "high", Soft = true,
                Silent = cfg.PcSilent || Str(data, "sound", 200) == "none"
            };
            object list;
            if (data.TryGetValue("actions", out list) && list is IEnumerable)
                foreach (object x in (IEnumerable)list)
                {
                    var a = x as Dict;
                    string id = a == null ? null : Str(a, "action", 200);
                    if (id == null || c.Buttons.Count == 3) continue;
                    string link = id == "URI" ? Link(Str(a, "uri", 2000)) : null;
                    if (id == "URI" && link == null) continue;
                    c.Buttons.Add(new KeyValuePair<string, Action>(Str(a, "title", 60) ?? id, delegate
                    {
                        if (link != null) App.Browse(link);
                        else Answer(id, title, text, c.Tag);
                    }));
                }
            double? secs = Num(data, "timeout");
            if (secs == null) secs = c.Buttons.Count > 0 ? cfg.ButtonSeconds : cfg.MessageSeconds;
            bool stays = secs == 0 || Bool(data, "sticky") == true || Bool(data, "persistent") == true;
            c.Seconds = stays ? 0 : (int)Math.Max(3, Math.Min(86400, secs.Value));
            Stack.Add(c);
        }

        async void Answer(string action, string title, string text, string tag)
        {
            var d = new Dict { { "action", action }, { "message", text }, { "device_name", Environment.MachineName } };
            if (title != null) d["title"] = title;
            if (tag != null) d["tag"] = tag;
            string err = null;
            try { await fire("mobile_app_notification_action", d); }
            catch (Exception e) { err = e.GetBaseException().Message; }
            if (err != null) Hint(L.T("Antwort nicht gesendet: ") + err);
        }

        // Nur Webseiten: Adresse mit http(s) oder Pfad in Home Assistant. Nie Programme oder Dateien.
        string Link(string s)
        {
            if (s == null) return null;
            if (s.StartsWith("/", StringComparison.Ordinal)) s = App.Me.Client.Address + s;
            Uri u;
            return Uri.TryCreate(s, UriKind.Absolute, out u) && (u.Scheme == "http" || u.Scheme == "https") ? u.AbsoluteUri : null;
        }

        // ---------- Befehle ----------

        void Command(string name, Dict data)
        {
            if (!cfg.PcCommands)
            {
                Hint(L.T("Befehl „{0}“ abgelehnt. Erlauben kannst du Befehle in den Einstellungen unter PC.", Cut(name, 60)));
                return;
            }
            switch (name)
            {
                case "command_lock":
                    if (!LockWorkStation()) throw new System.ComponentModel.Win32Exception();
                    break;
                case "command_sleep": Sleep(); break;
                case "command_shutdown": Countdown(L.T("Der PC wird in {0} Sekunden heruntergefahren."), 30, delegate { TurnOff("/s"); }); break;
                case "command_restart": Countdown(L.T("Der PC wird in {0} Sekunden neu gestartet."), 30, delegate { TurnOff("/r"); }); break;
                case "command_open_url":
                    string link = Link(Str(data, "url", 2000));
                    if (link == null) throw new ArgumentException(L.T("Unter data fehlt url mit einer Adresse (http oder https) oder einem Pfad in Home Assistant."));
                    App.Browse(link);
                    break;
                case "command_launch_app":
                    string app = Str(data, "app", 200);
                    if (app == null) throw new ArgumentException(L.T("Unter data fehlt app mit dem Namen des Programms."));
                    PcProgram found = cfg.PcPrograms.FirstOrDefault(x => string.Equals(x.Name, app.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (found == null) throw new ArgumentException(L.T("„{0}“ steht nicht in der Liste der Programme. Hinzufügen kannst du es in den Einstellungen unter PC.", Cut(app, 60)));
                    Launch(found);
                    break;
                case "command_screen_off":
                    // WM_SYSCOMMAND / SC_MONITORPOWER, 2 = aus. Geht bei der naechsten Eingabe wieder an.
                    DefWindowProc(App.Me.Pc.Window, 0x112, new IntPtr(0xF170), new IntPtr(2));
                    break;
                case "command_volume":
                    double? level = Num(data, "level");
                    if (level == null || level < 0 || level > 100) throw new ArgumentException(L.T("Unter data fehlt level mit 0 bis 100."));
                    Sound((float)(level.Value / 100), null);
                    break;
                case "command_mute":
                    bool? mute = Bool(data, "mute");
                    if (mute == null && data.ContainsKey("mute")) throw new ArgumentException(L.T("mute muss true oder false sein."));
                    Sound(null, mute ?? true);
                    break;
                case "command_media":
                    byte key;
                    switch (Str(data, "media_command", 40))
                    {
                        case "next": key = 0xB0; break;
                        case "previous": key = 0xB1; break;
                        case "stop": key = 0xB2; break;
                        case "play_pause": key = 0xB3; break;
                        default: throw new ArgumentException(L.T("Unter data fehlt media_command mit play_pause, next, previous oder stop."));
                    }
                    keybd_event(key, 0, 1, IntPtr.Zero);
                    keybd_event(key, 0, 3, IntPtr.Zero);
                    break;
                default: throw new ArgumentException(L.T("Diesen Befehl gibt es nicht."));
            }
        }

        static async void Sound(float? level, bool? mute)
        {
            string err = null;
            try { await Task.Run(() => PcSensors.SetSound(level, mute)); }
            catch (Exception e) { err = e.GetBaseException().Message; }
            if (err != null) Hint(L.T("Lautstärke nicht geändert: ") + err);
        }

        // Sitzt jemand davor, bleiben zehn Sekunden zum Abbrechen
        static void Sleep()
        {
            if (App.Me.Pc.Locked || Native.IdleSeconds() >= 60) { Stack.Remove(Own + "power"); Suspend(); }
            else Countdown(L.T("Der PC geht in {0} Sekunden in den Energiesparmodus."), 10, Suspend);
        }

        // Es laeuft immer nur ein Countdown: der neueste Befehl ersetzt den vorigen
        static void Countdown(string text, int seconds, Action then)
        {
            var c = new Card { Tag = Own + "power", Text = text, Seconds = seconds, Color = Format.LevelColor(null, 1), Always = true, Expired = then };
            c.Buttons.Add(new KeyValuePair<string, Action>(L.T("Abbrechen"), delegate { }));
            Stack.Add(c);
        }

        static async void Suspend()
        {
            int err = 0;
            // Kehrt erst nach dem Aufwachen zurueck
            bool ok = await Task.Run(() => { bool r = SetSuspendState(false, false, false); err = Marshal.GetLastWin32Error(); return r; });
            if (!ok) Hint(L.T("Energiesparen nicht möglich: ") + new System.ComponentModel.Win32Exception(err).Message);
        }

        // Ohne /f: ein Programm mit ungespeicherter Arbeit kann das Ausschalten noch aufhalten
        static async void TurnOff(string how)
        {
            string err = null;
            try
            {
                int code = await Task.Run(() =>
                {
                    var i = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), how + " /t 0") { UseShellExecute = false, CreateNoWindow = true };
                    using (Process p = Process.Start(i)) { p.WaitForExit(); return p.ExitCode; }
                });
                if (code != 0) err = new System.ComponentModel.Win32Exception(code).Message;
            }
            catch (Exception e) { err = e.GetBaseException().Message; }
            if (err != null) Hint(L.T("Ausschalten nicht möglich: ") + err);
        }

        // Was gestartet wird, steht allein in den Einstellungen. Home Assistant schickt nur den Namen, nie Pfad oder Parameter.
        static async void Launch(PcProgram x)
        {
            string err = null;
            try
            {
                await Task.Run(() =>
                {
                    var i = new ProcessStartInfo(x.Path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(x.Path) };
                    using (Process.Start(i)) { }
                });
            }
            catch (Exception e) { err = e.GetBaseException().Message; }
            if (err != null) Hint(L.T("„{0}“ nicht gestartet: {1}", x.Name, err));
        }

        // ---------- Angaben lesen ----------

        static string Cut(string s, int max) { return s.Length > max ? s.Substring(0, max) + "…" : s; }

        static string Str(Dict d, string key, int max)
        {
            object o;
            if (!d.TryGetValue(key, out o) || o == null) return null;
            string s = Convert.ToString(o, CultureInfo.InvariantCulture);
            return s == "" ? null : Cut(s, max);
        }

        static double? Num(Dict d, string key)
        {
            double n;
            return double.TryParse(Str(d, key, 40), NumberStyles.Float, CultureInfo.InvariantCulture, out n) && !double.IsNaN(n) ? n : (double?)null;
        }

        static bool? Bool(Dict d, string key)
        {
            switch ((Str(d, key, 10) ?? "").ToLowerInvariant())
            {
                case "true": case "on": case "1": return true;
                case "false": case "off": case "0": return false;
                default: return null;
            }
        }

        [DllImport("user32.dll", SetLastError = true)] static extern bool LockWorkStation();
        [DllImport("user32.dll")] static extern IntPtr DefWindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
        [DllImport("powrprof.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool SetSuspendState([MarshalAs(UnmanagedType.U1)] bool hibernate, [MarshalAs(UnmanagedType.U1)] bool force, [MarshalAs(UnmanagedType.U1)] bool noWake);
    }
}
