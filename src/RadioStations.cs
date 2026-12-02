using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace BannerlordRadio
{
    internal sealed class RadioStations
    {
        private readonly string _file;

        internal RadioStations(string file) => _file = file;

        internal static bool TryParse(string value, out Uri address)
        {
            address = null;
            return value.Length <= 2048 && Uri.TryCreate(value.Trim(), UriKind.Absolute, out address)
                && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps)
                && address.UserInfo.Length == 0 && !address.AbsoluteUri.Contains("\"")
                && !IsPlatformPage(address.IdnHost);
        }

        private static bool IsPlatformPage(string host)
        {
            string[] platforms = { "youtube.com", "youtu.be", "spotify.com", "spotify.link", "soundcloud.com",
                "bandcamp.com", "apple.com", "deezer.com", "tidal.com", "mixcloud.com" };
            return host.StartsWith("music.amazon.", StringComparison.OrdinalIgnoreCase) ||
                platforms.Any(domain => host.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
                    host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase));
        }

        internal IEnumerable<(string Name, Uri Address)> Read()
        {
            if (!File.Exists(_file))
                yield break;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string line in File.ReadLines(_file, Encoding.UTF8))
            {
                int split = line.IndexOf('|');
                if (split <= 0 || !TryParse(line.Substring(split + 1), out Uri address))
                    continue;
                string name = line.Substring(0, split).Trim();
                if (ValidName(name) && seen.Add(address.AbsoluteUri))
                    yield return (name, address);
            }
        }

        internal static bool ValidName(string name) =>
            name.Length > 0 && name.Length <= 120 && !name.Any(c => char.IsControl(c) || c == '|');

        internal void Change(Uri previous, string name, Uri address)
        {
            var entries = Read().Where(x => x.Address.AbsoluteUri != previous?.AbsoluteUri &&
                x.Address.AbsoluteUri != address?.AbsoluteUri).ToList();
            if (address != null)
                entries.Add((name, address));
            Directory.CreateDirectory(Path.GetDirectoryName(_file));
            string temporary = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllLines(temporary, entries.Select(x => x.Name + " | " + x.Address.AbsoluteUri), new UTF8Encoding(false));
                if (File.Exists(_file))
                    File.Replace(temporary, _file, null);
                else
                    File.Move(temporary, _file);
            }
            finally
            {
                File.Delete(temporary);
            }
        }
    }
}
