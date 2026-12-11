using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HaTaskbar
{
    public static class Format
    {
        // Zustaende: deutsch, englisch, ukrainisch. Nicht ueber L.T, weil dasselbe deutsche Wort Verschiedenes heissen kann.
        static readonly Dictionary<string, string[]> Words = new Dictionary<string, string[]> {
            {"on",All("An","On","Увімк.")},{"off",All("Aus","Off","Вимк.")},{"open",All("Offen","Open","Відчинено")},{"closed",All("Zu","Closed","Зачинено")},{"opening",All("Öffnet","Opening","Відчиняється")},
            {"closing",All("Schließt","Closing","Зачиняється")},{"locked",All("Verriegelt","Locked","Замкнено")},{"unlocked",All("Offen","Unlocked","Відімкнено")},{"locking",All("Verriegelt …","Locking","Замикається …")},{"unlocking",All("Entriegelt …","Unlocking","Відмикається …")},
            {"jammed",All("Klemmt","Jammed","Заклинило")},{"home",All("Zuhause","Home","Вдома")},{"not_home",All("Unterwegs","Away","Не вдома")},{"heat",All("Heizen","Heating","Обігрів")},{"cool",All("Kühlen","Cooling","Охолодження")},
            {"heat_cool",All("Heizen/Kühlen","Heat/cool","Обігрів/охолодження")},{"dry",All("Entfeuchten","Drying","Осушення")},{"fan_only",All("Lüften","Fan only","Вентиляція")},{"auto",All("Auto","Auto","Авто")},{"idle",All("Bereit","Idle","Очікування")},{"playing",All("Läuft","Playing","Відтворення")},{"paused",All("Pause","Paused","Пауза")},{"buffering",All("Lädt","Buffering","Буферизація")},
            {"standby",All("Standby","Standby","Режим очікування")},{"docked",All("Ladestation","Docked","На док-станції")},{"cleaning",All("Reinigt","Cleaning","Прибирає")},{"returning",All("Fährt zurück","Returning","Повертається")},{"error",All("Fehler","Error","Помилка")},
            {"sunny",All("Sonnig","Sunny","Сонячно")},{"clear-night",All("Klar","Clear","Ясно")},{"cloudy",All("Bewölkt","Cloudy","Хмарно")},{"partlycloudy",All("Teils bewölkt","Partly cloudy","Мінлива хмарність")},{"rainy",All("Regen","Rain","Дощ")},
            {"pouring",All("Starkregen","Heavy rain","Злива")},{"snowy",All("Schnee","Snow","Сніг")},{"snowy-rainy",All("Schneeregen","Sleet","Мокрий сніг")},{"fog",All("Nebel","Fog","Туман")},{"windy",All("Windig","Windy","Вітряно")},
            {"windy-variant",All("Windig","Windy","Вітряно")},{"hail",All("Hagel","Hail","Град")},{"lightning",All("Gewitter","Thunderstorm","Гроза")},{"lightning-rainy",All("Gewitter","Thunderstorm","Гроза")},{"exceptional",All("Unwetter","Severe weather","Негода")} };

        static string[] All(string de, string en, string uk) { return new[] { de, en, uk }; }

        // Zeichen aus der Windows-Schrift "Segoe Fluent Icons"
        public static readonly string[][] Icons = {
            new[]{"","Keins",""}, new[]{"temp","Thermometer","\uE9CA"}, new[]{"drop","Tropfen","\uEB42"}, new[]{"sun","Sonne","\uE706"},
            new[]{"cloud","Wolke","\uE753"}, new[]{"leaf","Blatt","\uE8BE"}, new[]{"bolt","Blitz","\uE945"}, new[]{"battery","Batterie","\uE83F"},
            new[]{"bulb","Lampe","\uEA80"}, new[]{"home","Haus","\uE80F"}, new[]{"lock","Schloss","\uE72E"}, new[]{"people","Personen","\uE716"},
            new[]{"car","Fahrzeug","\uE804"}, new[]{"tv","Fernseher","\uE7F4"}, new[]{"music","Musik","\uEC4F"}, new[]{"clock","Uhr","\uE823"},
            new[]{"bell","Glocke","\uEA8F"}, new[]{"power","Ein/Aus","\uE7E8"}, new[]{"camera","Kamera","\uE722"} };

        public static readonly string[][] Colors = {
            new[]{"","Standard"}, new[]{"Blue","Blau"}, new[]{"Green","Grün"}, new[]{"Yellow","Gelb"}, new[]{"Red","Rot"}, new[]{"Purple","Lila"} };

        static object[] ListOf(EntityState s, string key)
        {
            object v;
            if (s == null || !s.Attr.TryGetValue(key, out v) || v is string || !(v is System.Collections.IEnumerable)) return new object[0];
            return ((System.Collections.IEnumerable)v).Cast<object>().ToArray();
        }

        public static string[] Texts(EntityState s, string key) { return ListOf(s, key).Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)).ToArray(); }

        // Eingetippte Zahl, mit Komma oder Punkt
        public static double? Parse(string text)
        {
            double v;
            return double.TryParse(text.Trim().Replace(',', '.').Replace('−', '-'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)
                && !double.IsNaN(v) && !double.IsInfinity(v) ? v : (double?)null;
        }

        public static double[] Numbers(EntityState s, string key)
        {
            return ListOf(s, key).Where(x => x != null).Select(x => Convert.ToDouble(x, CultureInfo.InvariantCulture)).ToArray();
        }

        static readonly string[] ColorModes = { "hs", "xy", "rgb", "rgbw", "rgbww" };
        public static bool Dimmable(EntityState s) { return ListOf(s, "supported_color_modes").Any(m => !"onoff".Equals(m) && !"unknown".Equals(m)); }
        public static bool HasColor(EntityState s) { return ListOf(s, "supported_color_modes").Any(m => ColorModes.Contains(m as string)); }
        public static bool HasWhite(EntityState s) { return ListOf(s, "supported_color_modes").Contains("color_temp"); }

        public static string Glyph(Item i)
        {
            foreach (string[] x in Icons) if (x[0] == i.Icon) return x[2];
            return "";
        }

        // Farbe fuer Stufe 1 (Warnung) oder 2 (Alarm): eigene des Werts, sonst die allgemeine. i darf fehlen.
        public static string LevelColor(Item i, int level)
        {
            return level == 2 ? ColorChoice.First("Alarm", i == null ? null : i.AlarmColor, App.Me.Cfg.AlarmColor)
                : ColorChoice.First("Warn", i == null ? null : i.WarnColor, App.Me.Cfg.WarnColor);
        }

        // own = false: was ohne eigene Kurvenfarbe gaelte
        public static string ChartColor(Item i, bool own = true)
        {
            return ColorChoice.First("Accent", own ? i.ChartColor : null, i.Color, App.Me.Cfg.ChartColor);
        }

        public static bool IsCamera(Item i) { return i.Entity.StartsWith("camera.", StringComparison.Ordinal) || i.Entity.StartsWith("image.", StringComparison.Ordinal); }

        // Fuer ColorChoice.Apply
        public static string Brush(Item i, EntityState s)
        {
            int level = Level(i, s) ?? 0;
            if (level > 0) return LevelColor(i, level);
            foreach (string[] x in Colors) if (x[0] != "" && x[0] == i.Color) return x[0];
            return "Fg";
        }

        static string Raw(Item i, EntityState s)
        {
            if (s == null) return null;
            string r = string.IsNullOrEmpty(i.Attribute) ? s.State : s.A(i.Attribute);
            return r == "unavailable" || r == "unknown" || r == "" ? null : r;
        }

        public static double? Number(Item i, EntityState s)
        {
            double v;
            string r = Raw(i, s);
            if (r == null || !double.TryParse(r, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return null;
            return double.IsNaN(v) || double.IsInfinity(v) ? (double?)null : v;
        }

        static string AutoUnit(Item i, EntityState s)
        {
            if (string.IsNullOrEmpty(i.Attribute)) return s.A("unit_of_measurement") ?? "";
            if (i.Attribute.EndsWith("temperature", StringComparison.Ordinal)) return "°C";
            return i.Attribute.EndsWith("humidity", StringComparison.Ordinal) ? "%" : "";
        }

        public static string Value(Item i, EntityState s)
        {
            string raw = Raw(i, s);
            if (raw == null) return "–";
            if (string.IsNullOrEmpty(i.Attribute) && IsCamera(i)) return L.T("Bild");
            double? n = Number(i, s);
            if (n == null)
            {
                string[] w = Word(i, s, raw);
                return w == null ? Moment(i, s, raw) ?? raw : w[L.Index];
            }

            double v = n.Value;
            string unit = AutoUnit(i, s);
            bool custom = !string.IsNullOrEmpty(i.Unit);
            string f;
            // Umrechnung in kW nur, wenn die Einheit auch dabeisteht
            if (unit == "W" && Math.Abs(v) >= 1000 && !custom && !i.HideUnit) { v /= 1000; unit = "kW"; f = "0.0"; }
            else if (unit == "W" || unit == "ppm" || unit == "%" || unit == "lx" || unit == "hPa") f = "0";
            else if (unit == "°C" || unit == "°F") f = "0.0";
            else f = Math.Abs(v) >= 100 ? "0" : "0.##";
            if (i.Decimals != null) f = "F" + Math.Max(0, Math.Min(3, i.Decimals.Value));
            string txt = v.ToString(f, L.Culture);
            if (txt.StartsWith("-", StringComparison.Ordinal))  // "-0" vermeiden, echtes Minuszeichen
                txt = txt.Trim('-', '0', ',', '.') == "" ? txt.Substring(1) : "−" + txt.Substring(1);
            if (i.HideUnit) return txt;
            if (custom) return txt + "\u00A0" + i.Unit;
            if (unit == "°C" || unit == "°F") return txt + "°";
            return unit == "" ? txt : txt + "\u00A0" + unit;
        }

        // Beschriftung einer Werteachse: ueberall dieselbe Einheit, so viele Stellen wie die Schrittweite braucht
        public static Func<double, string> Axis(Item i, EntityState s, double step, double top)
        {
            string unit = !string.IsNullOrEmpty(i.Unit) ? i.Unit : s == null ? "" : AutoUnit(i, s);
            bool kilo = unit == "W" && top >= 1000 && string.IsNullOrEmpty(i.Unit);
            if (kilo) { step /= 1000; unit = "kW"; }
            string f = "F" + Math.Max(0, Math.Min(6, (int)-Math.Floor(Math.Log10(step) + 1e-9)));
            string tail = i.HideUnit || unit == "" ? "" : unit == "°C" || unit == "°F" ? "°" : "\u00A0" + unit;
            return v => (v / (kilo ? 1000 : 1)).ToString(f, L.Culture).Replace('-', '−') + tail;
        }

        // Deutsch und englisch, null = kein bekanntes Wort
        static string[] Word(Item i, EntityState s, string raw)
        {
            string[] w;
            if (string.IsNullOrEmpty(i.Attribute) && i.Entity.StartsWith("binary_sensor.", StringComparison.Ordinal))
            {
                bool on = raw == "on";
                string dc = s.A("device_class");
                if (dc == "door" || dc == "window" || dc == "opening" || dc == "garage_door") return on ? All("Offen", "Open", "Відчинено") : All("Zu", "Closed", "Зачинено");
                if (dc == "motion" || dc == "occupancy" || dc == "presence") return on ? All("Erkannt", "Detected", "Виявлено") : All("Frei", "Clear", "Вільно");
                if (dc == "moisture") return on ? All("Nass", "Wet", "Мокро") : All("Trocken", "Dry", "Сухо");
            }
            return Words.TryGetValue(raw, out w) ? w : null;
        }

        static string Moment(Item i, EntityState s, string raw)
        {
            DateTimeOffset t;
            if (!string.IsNullOrEmpty(i.Attribute) || s.A("device_class") != "timestamp" ||
                !DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return null;
            DateTime l = t.LocalDateTime;
            return l.ToString(l.Date == DateTime.Today ? "HH:mm" : L.German ? "dd.MM. HH:mm" : "d MMM HH:mm", L.Culture);
        }

        // 0 = in Ordnung, 1 = Warnung, 2 = Alarm, null = Wert gerade unbekannt
        public static int? Level(Item i, EntityState s)
        {
            if (Raw(i, s) == null) return null;
            return Reached(i, s, i.AlarmAbove, i.AlarmBelow, i.AlarmState) ? 2 : Reached(i, s, i.WarnAbove, i.WarnBelow, i.WarnState) ? 1 : 0;
        }

        static bool Reached(Item i, EntityState s, double? above, double? below, string state)
        {
            double? n = Number(i, s);
            if (n != null && (n.Value >= above || n.Value <= below)) return true;
            string w = (state ?? "").Trim(), raw = Raw(i, s);
            if (w == "") return false;
            // Auch das Wort der anderen Sprache gilt: nach einem Wechsel warnt "Offen" weiterhin
            return new[] { raw, Value(i, s) }.Concat(Word(i, s, raw) ?? new string[0]).Any(x => w.Equals(x, StringComparison.OrdinalIgnoreCase));
        }
    }
}
