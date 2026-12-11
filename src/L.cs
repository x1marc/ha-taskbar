using System.Collections.Generic;
using System.Globalization;

namespace HaTaskbar
{
    // Sprache der Oberflaeche. Im Code steht der deutsche Text, die Uebersetzung in English.cs und Ukrainian.cs.
    // Fehlt dort ein Eintrag, erscheint der deutsche Text.
    public static class L
    {
        public static readonly string[][] Choices = { new[] { "de", "Deutsch" }, new[] { "en", "English" }, new[] { "uk", "Українська" } };
        static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE"), En = CultureInfo.GetCultureInfo("en-GB"), Uk = CultureInfo.GetCultureInfo("uk-UA");
        static readonly string Windows = FromWindows();

        static volatile string code = Windows;
        public static string Code { get { return code; } }
        public static bool English { get { return code == "en"; } }
        public static bool German { get { return code == "de"; } }
        // Stelle in Listen mit einem Text je Sprache: deutsch, englisch, ukrainisch
        public static int Index { get { string c = code; return c == "en" ? 1 : c == "uk" ? 2 : 0; } }
        public static CultureInfo Culture { get { string c = code; return c == "en" ? En : c == "uk" ? Uk : De; } }

        static string FromWindows()
        {
            string w = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            return w == "de" || w == "uk" ? w : "en";
        }

        public static bool Known(string language) { return language == "de" || language == "en" || language == "uk"; }

        // "de" | "en" | "uk", leer = wie Windows
        public static void Use(string language) { code = Known(language) ? language : Windows; }

        public static string T(string de)
        {
            if (de == null) return de;
            string c = code, t;
            Dictionary<string, string> words = c == "en" ? Translation.English : c == "uk" ? TranslationUk.Ukrainian : null;
            return words != null && words.TryGetValue(de, out t) ? t : de;
        }

        public static string T(string de, params object[] values) { return string.Format(Culture, T(de), values); }
    }
}
