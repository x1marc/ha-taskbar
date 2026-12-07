using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Microsoft.Win32;

namespace HaTaskbar
{
    using Dict = Dictionary<string, object>;

    // Liest die Werte dieses PCs. Read laeuft im Hintergrund, immer nur einmal gleichzeitig.
    public class PcSensors
    {
        // Schluessel, Titel, Erklaerung (Reiter PC)
        public static readonly string[][] Groups = {
            new[] { "load", "Auslastung", "Prozessor und Arbeitsspeicher in Prozent" },
            new[] { "disk", "Freier Speicherplatz", "Für jedes eingebaute Laufwerk" },
            new[] { "net", "Netzwerk", "Download und Upload, gemittelt" },
            new[] { "media", "Mikrofon und Kamera", "Ob gerade ein Programm darauf zugreift, z. B. in einer Besprechung" },
            new[] { "screen", "Bildschirm", "Ob er an ist und ob etwas im Vollbild läuft (Spiel, Video)" },
            new[] { "sound", "Lautstärke", "Lautstärke und Stummschaltung" },
            new[] { "system", "Windows", "Letzter Neustart und ob Windows einen Neustart braucht" },
            new[] { "app", "Aktives Programm", "Nur der Programmname, z. B. Google Chrome. Keine Fenstertitel, keine Webseiten." } };

        // Das aktive Programm verraet am meisten und ist deshalb anfangs aus
        public static readonly string[] Standard = { "load", "disk", "net", "media", "screen", "sound", "system" };

        class Def
        {
            public string Group, Name, Icon, Class, Unit, Drive;
            public bool Binary, Measure, Diagnostic;
        }

        static readonly Dictionary<string, Def> Defs = new Dictionary<string, Def> {
            { "aktiv", new Def { Name = "Aktiv", Icon = "mdi:monitor-account", Binary = true } },
            { "gesperrt", new Def { Name = "Gesperrt", Icon = "mdi:monitor-lock", Binary = true } },
            { "laedt", new Def { Name = "Lädt", Class = "battery_charging", Binary = true } },
            { "akku", new Def { Name = "Akku", Class = "battery", Unit = "%", Measure = true } },
            { "cpu", new Def { Group = "load", Name = "Prozessor", Icon = "mdi:cpu-64-bit", Unit = "%", Measure = true } },
            { "ram", new Def { Group = "load", Name = "Arbeitsspeicher", Icon = "mdi:memory", Unit = "%", Measure = true } },
            { "download", new Def { Group = "net", Name = "Download", Class = "data_rate", Unit = "Mbit/s", Measure = true } },
            { "upload", new Def { Group = "net", Name = "Upload", Class = "data_rate", Unit = "Mbit/s", Measure = true } },
            { "mikrofon", new Def { Group = "media", Name = "Mikrofon", Icon = "mdi:microphone", Binary = true } },
            { "kamera", new Def { Group = "media", Name = "Kamera", Icon = "mdi:webcam", Binary = true } },
            { "bildschirm", new Def { Group = "screen", Name = "Bildschirm", Icon = "mdi:monitor", Binary = true } },
            { "vollbild", new Def { Group = "screen", Name = "Vollbild", Icon = "mdi:fullscreen", Binary = true } },
            { "lautstaerke", new Def { Group = "sound", Name = "Lautstärke", Icon = "mdi:volume-high", Unit = "%" } },
            { "stumm", new Def { Group = "sound", Name = "Stumm", Icon = "mdi:volume-off", Binary = true } },
            { "neustart", new Def { Group = "system", Name = "Letzter Neustart", Class = "timestamp", Diagnostic = true } },
            { "neustart_noetig", new Def { Group = "system", Name = "Neustart nötig", Icon = "mdi:restart-alert", Binary = true, Diagnostic = true } },
            { "programm", new Def { Group = "app", Name = "Aktives Programm", Icon = "mdi:application-outline" } } };

        static Def Find(string id)
        {
            Def d;
            if (Defs.TryGetValue(id, out d)) return d;
            if (id.StartsWith("frei_", StringComparison.Ordinal) && id.Length == 6)
                return new Def { Group = "disk", Name = "Frei {0}", Drive = id.Substring(5).ToUpperInvariant(), Icon = "mdi:harddisk", Class = "data_size", Unit = "GiB", Measure = true };
            return null;
        }

        // null = gehoert immer dazu
        public static string GroupOf(string id) { Def d = Find(id); return d == null ? "" : d.Group; }

        static string TypeOf(string id) { return Find(id).Binary ? "binary_sensor" : "sensor"; }

        // disabled: null laesst stehen, was in Home Assistant eingestellt ist
        public static Dict Describe(string id, object value, bool? disabled)
        {
            Def f = Find(id);
            var d = new Dict { { "unique_id", id }, { "state", value }, { "type", TypeOf(id) }, { "name", f.Drive == null ? L.T(f.Name) : L.T(f.Name, f.Drive) } };
            if (f.Icon != null) d["icon"] = f.Icon;
            if (f.Class != null) d["device_class"] = f.Class;
            if (f.Unit != null) d["unit_of_measurement"] = f.Unit;
            if (f.Measure) d["state_class"] = "measurement";
            if (f.Diagnostic) d["entity_category"] = "diagnostic";
            if (disabled != null) d["disabled"] = disabled.Value;
            return new Dict { { "type", "register_sensor" }, { "data", d } };
        }

        public static Dict Update(Dictionary<string, object> values)
        {
            return new Dict { { "type", "update_sensor_states" }, { "data", values.Select(kv => new Dict {
                { "unique_id", kv.Key }, { "state", kv.Value }, { "type", TypeOf(kv.Key) } }).ToArray() } };
        }

        // ---------- Lesen ----------

        static readonly Guid DisplayState = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");
        readonly HwndSource window;
        readonly string boot = DateTimeOffset.Now.AddMilliseconds(-(double)GetTickCount64()).ToString("yyyy-MM-dd'T'HH:mm':00'zzz");
        volatile bool screenOn = true;
        IntPtr registration;

        ulong idle, total;
        readonly Dictionary<string, long[]> nics = new Dictionary<string, long[]>();
        readonly Stopwatch netClock = new Stopwatch();
        uint appPid;
        string appName;

        // Im Oberflaechen-Thread anlegen: Windows meldet den Bildschirmzustand an ein Fenster
        public PcSensors()
        {
            window = new HwndSource(new HwndSourceParameters("HA Taskbar PC") { Width = 0, Height = 0, WindowStyle = 0 });
            window.AddHook(OnMessage);
            Guid g = DisplayState;
            registration = RegisterPowerSettingNotification(window.Handle, ref g, 0);
            Cpu();
            Net();
        }

        public IntPtr Handle { get { return window.Handle; } }

        public void Stop()
        {
            if (registration != IntPtr.Zero) UnregisterPowerSettingNotification(registration);
            registration = IntPtr.Zero;
            window.Dispose();
        }

        IntPtr OnMessage(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            // WM_POWERBROADCAST / PBT_POWERSETTINGCHANGE: Guid, Laenge, Wert (0 aus, 1 an, 2 gedimmt)
            if (msg == 0x218 && w.ToInt64() == 0x8013 && (Guid)Marshal.PtrToStructure(l, typeof(Guid)) == DisplayState)
                screenOn = Marshal.ReadInt32(l, 20) != 0;
            return IntPtr.Zero;
        }

        // slow: auch die Messwerte, die nur in groesseren Abstaenden gesendet werden
        public Dictionary<string, object> Read(string[] groups, bool slow)
        {
            var r = new Dictionary<string, object>();
            Func<string, bool> on = groups.Contains;
            if (on("media"))
            {
                r["mikrofon"] = InUse("microphone");
                r["kamera"] = InUse("webcam");
            }
            if (on("screen"))
            {
                r["bildschirm"] = screenOn;
                r["vollbild"] = screenOn && Taskbar.FullscreenActive(Taskbar.Handle());
            }
            if (on("sound")) Try(() => Sound(r));
            if (on("app")) r["programm"] = Program();
            if (!slow) return r;
            if (on("load"))
            {
                r["cpu"] = Cpu();
                var m = new MEMORYSTATUSEX { Length = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
                if (GlobalMemoryStatusEx(ref m)) r["ram"] = (int)m.Load;
            }
            if (on("net"))
            {
                double[] n = Net();
                r["download"] = n == null ? (object)null : n[0];
                r["upload"] = n == null ? (object)null : n[1];
            }
            if (on("disk")) Try(() => Disks(r));
            if (on("system"))
            {
                r["neustart"] = boot;
                r["neustart_noetig"] = Exists(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired") ||
                    Exists(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            }
            return r;
        }

        // Ein Wert, der sich nicht lesen laesst, soll die anderen nicht aufhalten
        static void Try(Action a) { try { a(); } catch (Exception) { } }

        static bool Exists(string key) { using (var k = Registry.LocalMachine.OpenSubKey(key)) return k != null; }

        // Durchschnitt seit dem letzten Aufruf
        object Cpu()
        {
            long i, k, u;
            if (!GetSystemTimes(out i, out k, out u)) return null;
            ulong ni = (ulong)i, nt = (ulong)k + (ulong)u;  // Kernelzeit enthaelt die Leerlaufzeit
            ulong di = ni - idle, dt = nt - total;
            idle = ni;
            total = nt;
            return dt == 0 ? (object)null : (int)Math.Round(100.0 * (dt - Math.Min(di, dt)) / dt);
        }

        // Nur Anschluesse mit Gateway: sonst zaehlen Filtertreiber und VPN doppelt
        double[] Net()
        {
            double secs = netClock.Elapsed.TotalSeconds;
            netClock.Restart();
            long down = 0, up = 0;
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                try
                {
                    if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        n.GetIPProperties().GatewayAddresses.Count == 0) continue;
                    IPInterfaceStatistics s = n.GetIPStatistics();
                    long[] old;
                    if (nics.TryGetValue(n.Id, out old) && s.BytesReceived >= old[0] && s.BytesSent >= old[1])
                    {
                        down += s.BytesReceived - old[0];
                        up += s.BytesSent - old[1];
                    }
                    nics[n.Id] = new[] { s.BytesReceived, s.BytesSent };
                }
                catch (NetworkInformationException) { }  // Anschluss ist gerade verschwunden
            }
            if (secs < 1) return null;
            return new[] { Math.Round(down * 8 / 1e6 / secs, 1), Math.Round(up * 8 / 1e6 / secs, 1) };
        }

        static void Disks(Dictionary<string, object> r)
        {
            foreach (DriveInfo d in DriveInfo.GetDrives())
                Try(() =>
                {
                    // Google Drive gibt sich als eingebautes Laufwerk aus
                    if (d.DriveType == DriveType.Fixed && d.IsReady && d.VolumeLabel.IndexOf("Google Drive", StringComparison.OrdinalIgnoreCase) < 0)
                        r["frei_" + char.ToLowerInvariant(d.Name[0])] = (int)(d.AvailableFreeSpace >> 30);
                });
        }

        // Windows vermerkt je Programm Beginn und Ende des Zugriffs; Ende 0 heisst: laeuft noch
        public static bool InUse(string device)
        {
            using (var root = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\" + device))
            {
                if (root == null) return false;
                foreach (string n in root.GetSubKeyNames())
                {
                    using (var k = root.OpenSubKey(n))
                    {
                        if (k == null) continue;
                        if (n != "NonPackaged") { if (Open(k)) return true; continue; }
                        foreach (string p in k.GetSubKeyNames())
                            using (var e = k.OpenSubKey(p))
                                if (e != null && Open(e) && Running(p)) return true;
                    }
                }
            }
            return false;
        }

        static bool Open(RegistryKey k)
        {
            object a = k.GetValue("LastUsedTimeStart"), b = k.GetValue("LastUsedTimeStop");
            return a is long && b is long && (long)a != 0 && (long)b == 0;
        }

        // Nach einem Absturz bleibt der Vermerk offen. Der Schluessel ist der Pfad mit # statt \
        static bool Running(string key)
        {
            Process[] all = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(key.Substring(key.LastIndexOf('#') + 1)));
            foreach (Process p in all) p.Dispose();
            return all.Length > 0;
        }

        object Program()
        {
            uint pid;
            GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid);
            if (pid == 0) return appName;
            if (pid == appPid) return appName;
            string name = null;
            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    name = p.ProcessName;
                    string d = p.MainModule.FileVersionInfo.FileDescription;
                    if (!string.IsNullOrWhiteSpace(d)) name = d.Trim();
                }
            }
            catch (Exception) { }  // Programme mit Administratorrechten geben nur den Prozessnamen her
            if (name == null) return appName;
            appPid = pid;
            return appName = name.Length > 100 ? name.Substring(0, 100) : name;
        }

        static void Sound(Dictionary<string, object> r)
        {
            Speaker(v =>
            {
                float level;
                bool mute;
                Marshal.ThrowExceptionForHR(v.GetMasterVolumeLevelScalar(out level));
                Marshal.ThrowExceptionForHR(v.GetMute(out mute));
                r["lautstaerke"] = (int)Math.Round(level * 100);
                r["stumm"] = mute;
            });
        }

        public static void SetSound(float? level, bool? mute)
        {
            Speaker(v =>
            {
                Guid none = Guid.Empty;
                if (level != null) Marshal.ThrowExceptionForHR(v.SetMasterVolumeLevelScalar(level.Value, ref none));
                if (mute != null) Marshal.ThrowExceptionForHR(v.SetMute(mute.Value, ref none));
            });
        }

        static void Speaker(Action<IAudioEndpointVolume> use)
        {
            object en = new MMDeviceEnumerator(), dev = null, vol = null;
            try
            {
                IMMDevice d;
                Marshal.ThrowExceptionForHR(((IMMDeviceEnumerator)en).GetDefaultAudioEndpoint(0, 1, out d));
                dev = d;
                Guid id = typeof(IAudioEndpointVolume).GUID;
                Marshal.ThrowExceptionForHR(d.Activate(ref id, 23, IntPtr.Zero, out vol));
                use((IAudioEndpointVolume)vol);
            }
            finally
            {
                if (vol != null) Marshal.ReleaseComObject(vol);
                if (dev != null) Marshal.ReleaseComObject(dev);
                Marshal.ReleaseComObject(en);
            }
        }

        // ---------- Windows ----------

        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX { public uint Length, Load; public ulong A, B, C, D, E, F, G; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern IntPtr RegisterPowerSettingNotification(IntPtr h, ref Guid g, int flags);
        [DllImport("user32.dll")] static extern bool UnregisterPowerSettingNotification(IntPtr r);

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr list);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid id, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }

        // Reihenfolge wie in endpointvolume.h; die ungenutzten Plaetze halten nur die Stelle frei
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr n);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr n);
            [PreserveSig] int GetChannelCount(out uint n);
            [PreserveSig] int SetMasterVolumeLevel(float v, ref Guid c);
            [PreserveSig] int SetMasterVolumeLevelScalar(float v, ref Guid c);
            [PreserveSig] int GetMasterVolumeLevel(out float v);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
            [PreserveSig] int SetChannelVolumeLevel(uint n, float v, ref Guid c);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint n, float v, ref Guid c);
            [PreserveSig] int GetChannelVolumeLevel(uint n, out float v);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint n, out float v);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid c);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
        }
    }
}
