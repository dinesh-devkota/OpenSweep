using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace OpenSweep.Core
{
    /// <summary>Embedded catalogs keep the portable Windows app self-contained.</summary>
    public static class Loc
    {
        public const string SystemDefault = "System";
        public static readonly IReadOnlyDictionary<string, string> Languages = new Dictionary<string, string>
        {
            ["en"] = "English", ["zh-CN"] = "简体中文", ["zh-TW"] = "繁體中文",
            ["ja"] = "日本語", ["ko"] = "한국어", ["es"] = "Español",
            ["fr"] = "Français", ["de"] = "Deutsch", ["pt"] = "Português (Brasil)",
            ["ru"] = "Русский", ["it"] = "Italiano", ["ar"] = "العربية",
            ["hi"] = "हिन्दी", ["id"] = "Bahasa Indonesia"
        };

        // Capture the UI language independently of the user's date and number formats.
        static readonly string SystemTag = CultureInfo.CurrentUICulture.Name;
        static readonly Dictionary<string, string> English = Read("en");
        static volatile Dictionary<string, string> _strings = English;
        public static string Current { get; private set; } = "en";
        public static IReadOnlyDictionary<string, string> Strings => _strings;
        public static bool IsRightToLeft => Current == "ar";

        public static string Resolve(string preference, string systemTag = null)
        {
            if (preference != null && Languages.ContainsKey(preference)) return preference;
            var parts = (systemTag ?? SystemTag).ToLowerInvariant().Split('-', '_');
            if (parts[0] == "zh")
            {
                if (parts.Contains("hans") || parts.Contains("chs")) return "zh-CN";
                return parts.Any(p => p == "hant" || p == "cht" || p == "tw" || p == "hk" || p == "mo")
                    ? "zh-TW" : "zh-CN";
            }
            if (parts[0] == "in") return "id";
            return Languages.ContainsKey(parts[0]) ? parts[0] : "en";
        }

        static Dictionary<string, string> Read(string tag)
        {
            using (var stream = typeof(Loc).Assembly.GetManifestResourceStream("OpenSweep.Languages." + tag + ".xml"))
            {
                if (stream == null) throw new InvalidOperationException("Missing language catalog: " + tag);
                return XDocument.Load(stream, LoadOptions.PreserveWhitespace).Root.Elements("string")
                    .ToDictionary(s => (string)s.Attribute("key"), s => s.Value, StringComparer.Ordinal);
            }
        }

        public static void Apply(string preference)
        {
            var tag = Resolve(preference);
            if (tag == Current) return;
            _strings = tag == "en" ? English : Read(tag);
            Current = tag;
        }

        public static string T(string key) => _strings.TryGetValue(key, out var value) ? value : English[key];
        public static string F(string key, params object[] args) => string.Format(CultureInfo.CurrentCulture, T(key), args);
    }
}
