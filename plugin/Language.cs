using System;
using System.Globalization;
using BepInEx.Configuration;

namespace Crossplay
{
    internal static class Language
    {
        private static ConfigEntry<string> preference;
        internal static event Action Changed;

        internal static void Init(ConfigFile config)
        {
            string initial = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es" ? "es-ES" : "en";
            preference = config.Bind("Crossplay", "Language", initial,
                new ConfigDescription("English / Español (España)", new AcceptableValueList<string>("en", "es-ES")));
        }

        internal static string T(string spanish, string english) =>
            preference.Value == "es-ES" ? spanish : english;

        internal static void Toggle()
        {
            preference.Value = T("en", "es-ES");
            Changed?.Invoke();
        }
    }
}
