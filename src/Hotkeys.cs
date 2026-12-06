using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Input;
using System.Windows.Interop;

namespace HaTaskbar
{
    public class Hotkey
    {
        public int Mods { get; set; }       // 1 Alt, 2 Strg, 4 Umschalt, 8 Windows
        public int Vk { get; set; }         // 0 = noch nicht festgelegt
        public string Action { get; set; }  // "panel" | "search" | "ha" | "entity"
        public string Entity { get; set; }
        public string Name { get; set; }
    }

    // Systemweite Tastenkuerzel
    public class Hotkeys
    {
        readonly IntPtr hwnd;
        readonly Action<Hotkey> run;
        readonly Dictionary<int, Hotkey> active = new Dictionary<int, Hotkey>();
        public readonly HashSet<Hotkey> Taken = new HashSet<Hotkey>();  // von einem anderen Programm belegt

        public Hotkeys(IntPtr hwnd, Action<Hotkey> run)
        {
            this.hwnd = hwnd;
            this.run = run;
            HwndSource.FromHwnd(hwnd).AddHook(Hook);
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            Hotkey k;
            if (msg == 0x0312 && active.TryGetValue(w.ToInt32(), out k)) { handled = true; run(k); }
            return IntPtr.Zero;
        }

        public void Clear()
        {
            foreach (int id in active.Keys) Native.UnregisterHotKey(hwnd, id);
            active.Clear();
            Taken.Clear();
        }

        public void Apply(List<Hotkey> keys)
        {
            Clear();
            int id = 1;
            foreach (Hotkey k in keys)
            {
                if (k.Vk == 0 || (k.Action == "entity" && string.IsNullOrEmpty(k.Entity))) continue;
                if (Native.RegisterHotKey(hwnd, id, (uint)k.Mods | 0x4000, (uint)k.Vk)) active[id++] = k;  // 0x4000: kein Dauerfeuer
                else Taken.Add(k);
            }
        }

        public static string Text(Hotkey k)
        {
            if (k.Vk == 0) return "";
            string s = "";
            if ((k.Mods & 2) != 0) s += L.T("Strg+");
            if ((k.Mods & 1) != 0) s += "Alt+";
            if ((k.Mods & 4) != 0) s += L.T("Umschalt+");
            if ((k.Mods & 8) != 0) s += "Win+";
            Key key = KeyInterop.KeyFromVirtualKey(k.Vk);
            if (key >= Key.D0 && key <= Key.D9) return s + (char)('0' + (key - Key.D0));
            if (key >= Key.NumPad0 && key <= Key.NumPad9) return s + "Num " + (key - Key.NumPad0);
            string c = Typed(k.Vk, false);
            return s + (c.Length == 1 && !char.IsControl(c[0]) && c != " " ? c.ToUpper() : key == Key.Space ? L.T("Leertaste") : key.ToString());
        }

        // null = brauchbar, sonst der Grund dagegen
        public static string Problem(int mods, int vk)
        {
            Key key = KeyInterop.KeyFromVirtualKey(vk);
            bool function = key >= Key.F1 && key <= Key.F24;
            if ((mods & 11) == 0 && !function) return L.T("Bitte mit Strg, Alt oder Windows-Taste kombinieren");
            // Strg+Alt ist dasselbe wie AltGr: Strg+Alt+Q wuerde das @ unbenutzbar machen
            string c = Typed(vk, true);
            if ((mods & 3) == 3 && c != "" && !char.IsControl(c[0])) return L.T("Damit ließe sich „{0}“ (AltGr) nicht mehr tippen", c);
            return null;
        }

        static string Typed(int vk, bool altGr)
        {
            var state = new byte[256];
            if (altGr) state[0x11] = state[0x12] = 0x80;
            var sb = new StringBuilder(8);
            int n = Native.ToUnicode((uint)vk, 0, state, sb, 8, 4);  // 4: Tastaturzustand nicht veraendern
            return n > 0 ? sb.ToString(0, 1) : "";
        }
    }
}
