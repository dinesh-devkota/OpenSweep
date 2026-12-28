using System.Text.RegularExpressions;
using System.Xml.Serialization;
using OpenSweep.Core;

internal static partial class Program
{
    static async Task LanguageTests()
    {
        await Run("UI language follows script, region and explicit overrides", () => Sync(() =>
        {
            foreach (var tag in new[] { "zh", "zh-CN", "zh-SG", "zh-Hans", "zh-Hans-HK", "zh-CHS" })
                Equal("zh-CN", Loc.Resolve(Loc.SystemDefault, tag));
            foreach (var tag in new[] { "zh-TW", "zh-HK", "zh-MO", "zh-Hant", "zh-Hant-CN", "zh-CHT" })
                Equal("zh-TW", Loc.Resolve(null, tag));
            Equal("ja", Loc.Resolve("invalid", "ja-JP"));
            Equal("id", Loc.Resolve(null, "in-ID"));
            Equal("en", Loc.Resolve(null, "nl-NL"));
            foreach (var tag in Loc.Languages.Keys) Equal(tag, Loc.Resolve(tag, "fr-FR"));
        }));

        await Run("Existing settings default to system and language overrides persist", () => Sync(() =>
        {
            var serializer = new XmlSerializer(typeof(AppSettings));
            var settings = (AppSettings)serializer.Deserialize(new StringReader("<AppSettings><Theme>Dark</Theme></AppSettings>"));
            Equal(Loc.SystemDefault, settings.Language);
            settings.Language = "zh-TW";
            using var stream = new MemoryStream();
            serializer.Serialize(stream, settings);
            stream.Position = 0;
            var saved = (AppSettings)serializer.Deserialize(stream);
            Equal("zh-TW", saved.Language);
            Equal("Dark", saved.Theme);
        }));

        await Run("Embedded catalogs have matching keys, placeholders and file filters", () => Sync(() =>
        {
            static string Arguments(string value) => string.Join(" ", Regex.Matches(value, @"\{\d+[^}]*\}")
                .Select(m => m.Value).OrderBy(s => s, StringComparer.Ordinal));
            var original = Loc.Current;
            try
            {
                Loc.Apply("en");
                var english = Loc.Strings;
                Check(english.Count > 0, "Empty English catalog");
                foreach (var tag in Loc.Languages.Keys)
                {
                    Loc.Apply(tag);
                    Equal(tag, Loc.Current);
                    Equal(tag == "ar", Loc.IsRightToLeft);
                    Equal(english.Count, Loc.Strings.Count);
                    foreach (var (key, source) in english)
                    {
                        Check(Loc.Strings.TryGetValue(key, out var text) && !string.IsNullOrWhiteSpace(text), $"{tag}: {key}");
                        Check(Arguments(source) == Arguments(text), $"Format mismatch: {tag}/{key}");
                        if (source.Contains('|')) Equal(source.Split('|').Last(), text.Split('|').Last());
                        // Exercise the actual .NET formatter, including numeric specifiers.
                        Loc.F(key, 1, 2, 3, 4, 5, 6);
                    }
                }
                Loc.Apply("zh-CN");
                Equal("设置", Loc.T("Settings"));
                Loc.Apply("zh-TW");
                Equal("設定", Loc.T("Settings"));
                Loc.Apply("en");
                Equal("Settings", Loc.T("Settings"));
            }
            finally { Loc.Apply(original); }
        }));
    }
}
