using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace BannerlordRadio
{
    internal static class RadioCountryCodes
    {
        private static readonly (string Code, string English, string Turkish)[] Countries;
        private static readonly HashSet<string> Codes;

        static RadioCountryCodes()
        {
            using (var source = typeof(RadioCountryCodes).Assembly.GetManifestResourceStream("BannerlordRadio.Localization.xml"))
                Countries = XDocument.Load(source).Root.Element("Countries").Elements("Country")
                    .Select(x => ((string)x.Attribute("code"), (string)x.Attribute("en"), (string)x.Attribute("tr")))
                    .ToArray();
            Codes = new HashSet<string>(Countries.Select(x => x.Code), StringComparer.Ordinal);
        }

        internal static bool Contains(string code) => Codes.Contains(code);

        internal static IEnumerable<(string Code, string Name)> Choices(string language)
        {
            bool turkish = language == "tr";
            var comparer = StringComparer.Create(CultureInfo.GetCultureInfo(turkish ? "tr-TR" : "en-US"), true);
            return Countries.Select(country => (country.Code, Name: turkish ? country.Turkish : country.English))
                .OrderBy(country => country.Code == "TR" ? 0 : 1)
                .ThenBy(country => country.Name, comparer);
        }
    }
}
