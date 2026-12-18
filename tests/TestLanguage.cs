using System;
using System.Globalization;
using BepInEx.Configuration;
using Crossplay;

class TestLanguage {
    static void Check(string expected) {
        string actual = Language.T("es-ES", "en");
        if(actual != expected) throw new Exception(actual + " != " + expected);
    }
    static void Main(string[] args) {
        foreach(string locale in new[]{"es-ES","en-US","fr-FR"}) {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(locale);
            string path = System.IO.Path.Combine(args[0], locale + ".cfg");
            string initial = locale=="es-ES" ? "es-ES" : "en";
            string other = initial=="en" ? "es-ES" : "en";
            Language.Init(new ConfigFile(path,true));
            Check(initial);
            Language.Toggle();
            Check(other);
            Language.Init(new ConfigFile(path,true));
            Check(other);
            Language.Toggle();
            Check(initial);
            Console.WriteLine(locale + " OK");
        }
    }
}
