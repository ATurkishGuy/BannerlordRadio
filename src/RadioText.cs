using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace BannerlordRadio
{
    internal sealed class RadioText
    {
        private static readonly Locale[] Locales;
        private static readonly Dictionary<string, Locale> LocalesById;
        private static readonly Dictionary<string, Locale> GameLanguages;
        private static readonly Locale English;
        private Locale _current;

        static RadioText()
        {
            using (var source = typeof(RadioText).Assembly.GetManifestResourceStream("BannerlordRadio.Localization.xml"))
            {
                Locales = XDocument.Load(source).Root.Elements("Locale").Select(x => new Locale(
                    (string)x.Attribute("id"),
                    (string)x.Attribute("name"),
                    (string)x.Attribute("game"),
                    x.Elements("Text").ToDictionary(t => (string)t.Attribute("id"), t => t.Value, StringComparer.Ordinal)))
                    .ToArray();
            }
            LocalesById = Locales.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);
            GameLanguages = Locales.Where(x => x.GameLanguage != null)
                .ToDictionary(x => x.GameLanguage, StringComparer.OrdinalIgnoreCase);
            English = LocalesById["en"];
        }

        internal static IReadOnlyList<Locale> Choices => Locales;

        internal RadioText() => _current = English;

        internal string LanguageId => _current.Id;

        internal string this[string id]
        {
            get
            {
                if (_current.Text.TryGetValue(id, out string value))
                    return value;
                return English.Text.TryGetValue(id, out value) ? value : id;
            }
        }

        internal bool Select(string preference, string gameLanguage)
        {
            Locale next;
            if (string.Equals(preference, "auto", StringComparison.OrdinalIgnoreCase))
                GameLanguages.TryGetValue(gameLanguage ?? "", out next);
            else
                LocalesById.TryGetValue(preference ?? "", out next);

            next = next ?? English;
            if (_current == next)
                return false;

            _current = next;
            return true;
        }

        internal sealed class Locale
        {
            internal Locale(string id, string name, string gameLanguage, Dictionary<string, string> text)
            {
                Id = id;
                Name = name;
                GameLanguage = gameLanguage;
                Text = text;
            }

            internal string Id { get; }
            internal string Name { get; }
            internal string GameLanguage { get; }
            internal Dictionary<string, string> Text { get; }
        }
    }
}