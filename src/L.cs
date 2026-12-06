using System.Globalization;

namespace HaTaskbar
{
    // Sprache der Oberflaeche. Im Code steht der deutsche Text, die Uebersetzung in English.cs.
    // Fehlt dort ein Eintrag, erscheint der deutsche Text.
    public static class L
    {
        public static readonly string[][] Choices = { new[] { "de", "Deutsch" }, new[] { "en", "English" } };
        static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE"), En = CultureInfo.GetCultureInfo("en-GB");
        static readonly bool Windows = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "de";

        static volatile bool english = Windows;
        public static bool English { get { return english; } }
        public static CultureInfo Culture { get { return english ? En : De; } }

        // "de" | "en", leer = wie Windows
        public static void Use(string language) { english = language == null ? Windows : language == "en"; }

        public static string T(string de)
        {
            string en;
            return english && de != null && Translation.English.TryGetValue(de, out en) ? en : de;
        }

        public static string T(string de, params object[] values) { return string.Format(Culture, T(de), values); }
    }
}
