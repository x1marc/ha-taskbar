using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using System.Windows.Controls;

namespace HaTaskbar
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int L, T, R, B;
        public bool Upright { get { return B - T > R - L; } }  // Taskleiste am linken oder rechten Rand
    }

    public static class Native
    {
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern IntPtr SetParent(IntPtr h, IntPtr parent);
        [DllImport("user32.dll")] public static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, uint f);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr m, WinEventProc p, uint pid, uint tid, uint f);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr h);
        [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint Size, Time; }
        [StructLayout(LayoutKind.Sequential)] public struct POWERSTATUS { public byte AcLine, BatteryFlag, BatteryPercent, Saver; public int Life, FullLife; }
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int ToUnicode(uint vk, uint scan, byte[] state, StringBuilder s, int n, uint flags);
        [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
        [DllImport("kernel32.dll")] public static extern bool GetSystemPowerStatus(out POWERSTATUS p);

        // Nicht in Alt+Tab (TOOLWINDOW), nimmt keinen Fokus (NOACTIVATE)
        public static void NoActivate(System.Windows.Window w)
        {
            IntPtr h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80 | 0x08000000);
        }

        // Auch beim Anklicken nicht aktiv werden
        public static void NeverActivate(System.Windows.Window w)
        {
            NoActivate(w);
            ((System.Windows.Interop.HwndSource)System.Windows.PresentationSource.FromVisual(w)).AddHook(
                delegate(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
                {
                    if (msg != 0x21) return IntPtr.Zero;  // WM_MOUSEACTIVATE
                    handled = true;
                    return new IntPtr(3);  // MA_NOACTIVATE
                });
        }

        // Sekunden seit der letzten Eingabe mit Maus oder Tastatur
        public static uint IdleSeconds()
        {
            var li = new LASTINPUTINFO { Size = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
            GetLastInputInfo(ref li);
            return unchecked((uint)Environment.TickCount - li.Time) / 1000;
        }

        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
    }

    // Taskleiste auf einem weiteren Bildschirm. Es gibt sie nur, wenn Windows sie auf allen Anzeigen zeigt.
    public class SideBar
    {
        public IntPtr Handle;
        public string Id;     // Nummer, die Windows dem Bildschirm gibt
        public string Label;
    }

    public static class Taskbar
    {
        const string Side = "Shell_SecondaryTrayWnd";

        public static Native.MONITORINFO Screen(IntPtr window)
        {
            var mi = new Native.MONITORINFO { Size = Marshal.SizeOf(typeof(Native.MONITORINFO)) };
            Native.GetMonitorInfo(Native.MonitorFromWindow(window, 2), ref mi);
            return mi;
        }

        public static List<SideBar> Others()
        {
            var list = new List<SideBar>();
            RECT main = Screen(Handle()).Monitor;
            for (IntPtr h = Native.FindWindowEx(IntPtr.Zero, IntPtr.Zero, Side, null); h != IntPtr.Zero; h = Native.FindWindowEx(IntPtr.Zero, h, Side, null))
            {
                Native.MONITORINFO mi = Screen(h);
                string id = new string((mi.Device ?? "").Where(char.IsDigit).ToArray());
                RECT m = mi.Monitor;
                string label = m.L >= main.R ? L.T("Bildschirm {0} (rechts)", id) : m.R <= main.L ? L.T("Bildschirm {0} (links)", id)
                    : m.B <= main.T ? L.T("Bildschirm {0} (oben)", id) : L.T("Bildschirm {0} (unten)", id);
                list.Add(new SideBar { Handle = h, Id = id, Label = label });
            }
            return list;
        }

        public static IntPtr MouseScreen()
        {
            Native.POINT p;
            Native.GetCursorPos(out p);
            return Native.MonitorFromPoint(p, 2);
        }

        // Rand des Bildschirms, an dem die Leiste steht. Seit Windows 11 26H2 geht wieder jeder.
        public static Dock Edge(IntPtr bar, RECT b)
        {
            RECT m = Screen(bar).Monitor;
            if (b.Upright) return b.L + b.R < m.L + m.R ? Dock.Left : Dock.Right;
            return b.T + b.B < m.T + m.B ? Dock.Top : Dock.Bottom;
        }

        public static IntPtr Handle() { return Native.FindWindow("Shell_TrayWnd", null); }

        // Deckt das Vordergrundfenster den ganzen Monitor der Taskleiste ab (Spiel, Video)?
        public static bool FullscreenActive(IntPtr bar)
        {
            IntPtr f = Native.GetForegroundWindow();
            if (f == IntPtr.Zero) return false;
            var cls = new StringBuilder(128);
            Native.GetClassName(f, cls, 128);
            string c = cls.ToString();
            // Desktop, Startmenue, Suche, Alt+Tab und Benachrichtigungen sind auch bildschirmfuellend
            if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == Side || c == "Windows.UI.Core.CoreWindow" ||
                c == "XamlExplorerHostIslandWindow" || c == "ForegroundStaging") return false;
            IntPtr mon = Native.MonitorFromWindow(bar, 2);
            if (Native.MonitorFromWindow(f, 2) != mon) return false;
            Native.MONITORINFO mi = Screen(bar);
            RECT r;
            if (!Native.GetWindowRect(f, out r)) return false;
            // Maximierte Fenster ragen bei automatisch ausgeblendeter Leiste ueber den Rand: nicht als Vollbild werten
            return r.L == mi.Monitor.L && r.T == mi.Monitor.T && r.R == mi.Monitor.R && r.B == mi.Monitor.B;
        }

        // Liegt die Taskleiste (oder ein anderes ihrer Fenster) ueber unserem?
        public static bool IsAbove(IntPtr bar, IntPtr mine)
        {
            for (IntPtr h = Native.GetWindow(mine, 3); h != IntPtr.Zero; h = Native.GetWindow(h, 3))
                if (h == bar) return true;
            return false;
        }

        // Freie Abschnitte (Pixel, absolut) vor dem Infobereich, bei senkrechter Leiste von oben nach unten. Laeuft im Hintergrund-Thread.
        public static List<KeyValuePair<int, int>> Gaps(IntPtr bar, RECT b)
        {
            RECT t;
            bool up = b.Upright;
            int first = up ? b.T : b.L, last = up ? b.B : b.R;
            var cls = new StringBuilder(128);
            Native.GetClassName(bar, cls, 128);
            bool side = cls.ToString() == Side;  // dort sind Uhr und Symbole auch nur Knoepfe, ohne eigenes Fenster
            IntPtr tray = Native.FindWindowEx(bar, IntPtr.Zero, "TrayNotifyWnd", null);
            int end = last;
            if (!side)
            {
                int start = tray != IntPtr.Zero && Native.GetWindowRect(tray, out t) ? (up ? t.T : t.L) : 0;
                if (start > first && start < last) end = start;
                else if (up) side = true;
                else end = last - 350;
            }

            var req = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
            req.Add(AutomationElement.BoundingRectangleProperty);
            req.Add(AutomationElement.AutomationIdProperty);
            req.Add(AutomationElement.ProcessIdProperty);
            int me = System.Diagnostics.Process.GetCurrentProcess().Id;  // unsere Anzeige haengt selbst in der Taskleiste
            var used = new List<KeyValuePair<int, int>>();
            var rects = new List<System.Windows.Rect>();
            AutomationElement root = AutomationElement.FromHandle(bar);  // vor Activate(), sonst nicht durchsuchbar
            System.Windows.Rect whole = root.Current.BoundingRectangle;
            using (req.Activate())
            {
                var found = root.FindAll(TreeScope.Descendants, new OrCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                    new PropertyCondition(AutomationElement.AutomationIdProperty, "TaskbarFrame")));
                foreach (AutomationElement e in found)
                {
                    var r = e.Cached.BoundingRectangle;
                    if (r.IsEmpty || r.Width < 2 || r.Height < 2 || e.Cached.ProcessId == me) continue;
                    if (e.Cached.AutomationId == "TaskbarFrame") whole = r;
                    else rects.Add(r);
                }
            }
            // Bei anderer Skalierung als auf dem Hauptbildschirm rechnet Windows Fenstermasse fuer uns um, diese hier aber nicht
            double size = whole.IsEmpty ? 0 : up ? whole.Height : whole.Width;
            double zoom = size < 1 ? 1 : (last - first) / size;
            double from = zoom == 1 ? first : up ? whole.Top : whole.Left;
            foreach (var r in rects)
            {
                int l = (int)(first + ((up ? r.Top : r.Left) - from) * zoom), right = (int)Math.Ceiling(first + ((up ? r.Bottom : r.Right) - from) * zoom);
                if (l < end) used.Add(new KeyValuePair<int, int>(l, right));
            }
            // Keine Uhr gefunden: ihren Platz trotzdem frei lassen
            int unit = up ? b.R - b.L : b.B - b.T;
            if (side && !used.Any(u => u.Value > last - 5 * unit && u.Value - u.Key > unit / 2)) end = last - 4 * unit;
            var gaps = new List<KeyValuePair<int, int>>();
            if (used.Count == 0) return gaps;  // Leiste gerade im Aufbau
            int x = first;
            foreach (var u in used.OrderBy(k => k.Key))
            {
                if (u.Key - x >= 60) gaps.Add(new KeyValuePair<int, int>(x, u.Key));
                x = Math.Max(x, u.Value);
            }
            if (end - x >= 60) gaps.Add(new KeyValuePair<int, int>(x, end));
            return gaps;
        }
    }
}
