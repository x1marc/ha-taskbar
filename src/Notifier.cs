using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace HaTaskbar
{
    // Meldet den Wechsel zu "Warnung" oder "Alarm" als Hinweis ueber der Taskleiste
    public class Notifier
    {
        static readonly TimeSpan Pause = TimeSpan.FromMinutes(10);  // gegen Flattern um den Grenzwert
        class Seen { public int Level; public string Rules; public readonly DateTime[] Sent = new DateTime[3]; }
        readonly Dictionary<Item, Seen> was = new Dictionary<Item, Seen>();
        public readonly Messages Stack;

        public Notifier()
        {
            Stack = new Messages(() => new Window[] { camera, pinned }.Where(w => w != null));
        }

        readonly Dictionary<string, string> triggers = new Dictionary<string, string>();
        CameraWindow camera, pinned;  // nach Ausloeser | vom Benutzer geoeffnet, bleibt stehen
        public event Action CameraChanged;

        void CheckCameras(Config cfg, Hub hub)
        {
            var fired = new List<Item>();
            var seen = new Dictionary<string, string>();
            foreach (Item i in cfg.Items)
            {
                EntityState s = hub.Get(i.Trigger);
                if (s == null || s.State == "unavailable" || s.State == "unknown") continue;
                seen[i.Trigger] = s.State;
                string before;
                if (!triggers.TryGetValue(i.Trigger, out before) || before == s.State) continue;
                // event und button tragen als Zustand den Zeitpunkt der letzten Ausloesung
                DateTimeOffset t;
                string d = i.Trigger.Split('.')[0];
                bool moment = d == "event" || d == "button" || d == "input_button";
                if (moment ? DateTimeOffset.TryParse(s.State, out t) && DateTimeOffset.Now - t < TimeSpan.FromMinutes(1) : s.State == "on") fired.Add(i);
            }
            foreach (var kv in seen) triggers[kv.Key] = kv.Value;
            if (fired.Count > 0) ShowCamera(fired[0]);
        }

        // Nach einem Ausloeser: verschwindet von selbst, aber nicht unter der Maus
        void ShowCamera(Item i)
        {
            if (IsPinned(i)) return;
            bool quiet = App.Me.Quiet.On;
            if (quiet || Taskbar.FullscreenActive(Taskbar.Handle()))
            {
                Note n = Stack.Record(new Card { Tag = "\u0002" + i.Entity, Title = i.Name ?? i.Entity, Text = L.T("Kamera ausgelöst") });
                if (quiet) App.Me.Quiet.Hold(n);
                return;
            }
            if (camera != null) camera.Close();
            CameraWindow w = camera = NewCamera(i);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(App.Me.Cfg.CameraSeconds) };
            timer.Tick += delegate { w.Close(); };
            w.MouseEnter += delegate { timer.Stop(); };
            w.MouseLeave += delegate { timer.Start(); };
            w.Closed += delegate { timer.Stop(); if (camera == w) camera = null; };
            w.Show();
            timer.Start();
        }

        public bool IsPinned(Item i) { return pinned != null && pinned.Item.Entity == i.Entity; }

        // Auf Wunsch geoeffnet: bleibt stehen, bis es geschlossen wird. Noch ein Klick schliesst es.
        public void TogglePinned(Item i)
        {
            bool same = IsPinned(i);
            ClosePinned();
            if (same) return;
            if (camera != null) camera.Close();
            CameraWindow w = pinned = NewCamera(i);
            w.Closed += delegate { if (pinned == w) pinned = null; };
            w.Show();
        }

        public void ClosePinned() { if (pinned != null) pinned.Close(); }

        CameraWindow NewCamera(Item i)
        {
            var w = new CameraWindow(i, Math.Min(App.Me.Cfg.CameraWidth, SystemParameters.WorkArea.Width - 40), PlaceCamera);
            w.MakeAdjustable();
            w.Closed += delegate { w.Dispatcher.BeginInvoke(new Action(Stack.Place)); };  // erst wenn camera/pinned leer sind
            w.Adjusted += delegate
            {
                Config cfg = App.Me.Cfg;
                Rect area = SystemParameters.WorkArea;
                bool corner = Math.Abs(area.Right - 12 - w.Left - w.ActualWidth) < 3 && Math.Abs(area.Bottom - 12 - w.Top - w.ActualHeight) < 3;
                cfg.CameraX = corner ? (double?)null : Math.Round(w.Left);
                cfg.CameraY = corner ? (double?)null : Math.Round(w.Top);
                cfg.CameraWidth = (int)w.PictureWidth;
                cfg.Save();
                if (CameraChanged != null) CameraChanged();
            };
            return w;
        }

        void PlaceCamera(CameraWindow w)
        {
            MoveCamera(w);
            Stack.Place();
        }

        static void MoveCamera(CameraWindow w)
        {
            Config cfg = App.Me.Cfg;
            Rect area = SystemParameters.WorkArea;
            if (cfg.CameraX == null || cfg.CameraY == null)
            {
                w.Left = area.Right - w.ActualWidth - 12;
                w.Top = Math.Max(area.Top + 8, area.Bottom - w.ActualHeight - 12);
                return;
            }
            double x = cfg.CameraX.Value, y = cfg.CameraY.Value;
            // Auf einem weiteren Bildschirm gilt die gesamte Flaeche. Ist er weg, rutscht das Fenster zurueck ins Sichtbare.
            if (!area.Contains(new Point(x + w.ActualWidth / 2, y + w.ActualHeight / 2)))
                area = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            w.Left = Math.Max(area.Left, Math.Min(x, area.Right - w.ActualWidth));
            w.Top = Math.Max(area.Top, Math.Min(y, area.Bottom - w.ActualHeight));
        }

        // Aenderungen aus den Einstellungen sofort zeigen
        public void UpdateCamera()
        {
            foreach (CameraWindow w in new[] { camera, pinned })
            {
                if (w == null) continue;
                w.SetWidth(App.Me.Cfg.CameraWidth);
                PlaceCamera(w);
            }
        }

        public void Check(Config cfg, Hub hub)
        {
            CheckCameras(cfg, hub);
            foreach (Item i in cfg.Items)
            {
                EntityState s = hub.Get(i.Entity);
                int? level = Format.Level(i, s);
                if (level == null) continue;
                int now = level.Value;
                string rules = string.Join("|", i.Entity, i.Attribute, i.WarnAbove, i.WarnBelow, i.WarnState, i.AlarmAbove, i.AlarmBelow, i.AlarmState);
                Seen o;
                // Beim Start schon bestehende Warnungen sieht man in der Leiste, ein bestehender Alarm wird gemeldet
                if (!was.TryGetValue(i, out o)) was[i] = o = new Seen { Rules = rules, Level = now == 2 ? 0 : now };
                // Grenze gerade geaendert: beim Tippen von 1500 soll die 1 nichts ausloesen
                if (o.Rules != rules) { o.Rules = rules; o.Level = now; }
                bool tell = now == 2 ? !i.AlarmQuiet : i.Notify;
                // In der Pause bleibt die alte Stufe stehen: haelt der Zustand an, wird er danach gemeldet
                if (now > o.Level && tell && DateTime.UtcNow - o.Sent[now] < Pause) continue;
                if (now > o.Level && tell)
                {
                    o.Sent[now] = DateTime.UtcNow;
                    string name = i.Name ?? i.Entity, place = hub.Place(i.Entity);
                    if (place != null) name += " · " + place;
                    if (now == 2) ShowAlarm(name, L.T("Alarm: jetzt ") + Format.Value(i, s), i);
                    else Show(name, L.T("Jetzt ") + Format.Value(i, s), i);
                }
                o.Level = now;
            }
        }

        // Eigener Hinweis der App. Je Titel steht hoechstens einer da.
        public void Show(string title, string text, Item source = null)
        {
            // Soft nur bei Warnungen: alles andere antwortet auf etwas, das der Benutzer gerade getan hat
            var c = new Card { Tag = "\u0001" + title, Title = title, Text = text, Seconds = App.Me.Cfg.MessageSeconds.Value, Color = Format.LevelColor(source, 1), Silent = true, Soft = source != null };
            if (Taskbar.FullscreenActive(Taskbar.Handle())) Stack.Record(c);  // nicht ins Spiel oder Video platzen
            else Stack.Add(c);
        }

        // Alarm: auch bei Vollbild. Ersetzt die Warnung desselben Werts, eine spaetere Warnung ersetzt ihn aber nicht.
        public void ShowAlarm(string title, string text, Item source)
        {
            Config cfg = App.Me.Cfg;
            Stack.Remove("\u0001" + title);
            Stack.Add(new Card { Tag = "\u0001Alarm " + title, Title = title, Text = text, Seconds = cfg.AlarmSeconds, Color = Format.LevelColor(source, 2), Alarm = true, Always = true, Silent = cfg.AlarmSilent });
        }
    }
}
