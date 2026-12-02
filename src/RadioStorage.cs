using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;

namespace BannerlordRadio
{
    internal sealed class RadioStorage
    {
        private const long LogLimit = 1024 * 1024;
        private static readonly Encoding Utf8 = new UTF8Encoding(false);
        private readonly string _settingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "Mount and Blade II Bannerlord", "Configs", "BannerlordRadio.txt");
        private readonly string _logPath;

        internal RadioStorage(string modulePath)
        {
            ModulePath = modulePath;
            SongsPath = Path.Combine(modulePath, "Songs");
            _logPath = Path.Combine(modulePath, "BannerlordRadio.log");
            Stations = new RadioStations(Path.Combine(Path.GetDirectoryName(_settingsPath), "RadioStations.txt"));
        }

        internal string ModulePath { get; }
        internal string SongsPath { get; }
        internal RadioStations Stations { get; }
        internal int Volume { get; set; } = 65;
        internal bool Shuffle { get; set; }
        internal bool Repeat { get; set; }
        internal bool Expanded { get; set; }
        internal HashSet<string> HiddenPlaylists { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal Dictionary<string, string> SongNames { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        internal HashSet<string> HiddenSongs { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal string LastSong { get; set; } = "";
        internal string Language { get; set; } = "auto";
        internal bool MuteGameMusic { get; set; } = true;

        internal void Load()
        {
            try
            {
                if (!File.Exists(_settingsPath))
                    return;

                foreach (string line in File.ReadLines(_settingsPath, Utf8))
                {
                    int separator = line.IndexOf('=');
                    if (separator < 0)
                        continue;

                    string value = line.Substring(separator + 1);
                    switch (line.Substring(0, separator))
                    {
                        case "Volume":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int volume))
                                Volume = Math.Max(0, Math.Min(200, volume));
                            break;
                        case "Shuffle":
                            if (bool.TryParse(value, out bool shuffle)) Shuffle = shuffle;
                            break;
                        case "Repeat":
                            if (bool.TryParse(value, out bool repeat)) Repeat = repeat;
                            break;
                        case "Expanded":
                            if (bool.TryParse(value, out bool expanded)) Expanded = expanded;
                            break;
                        case "HiddenPlaylist":
                            if (value.Length > 0) HiddenPlaylists.Add(value);
                            break;
                        case "MuteGameMusic":
                            if (bool.TryParse(value, out bool mute)) MuteGameMusic = mute;
                            break;
                        case "Language":
                            Language = value.Trim();
                            break;
                        case "SongName":
                            int split = value.IndexOf(':');
                            if (split > 0 && TryDecode(value.Substring(0, split), out string key)
                                && TryDecode(value.Substring(split + 1), out string title))
                                SongNames[key] = title;
                            break;
                        case "HiddenSong":
                            if (TryDecode(value, out string id)) HiddenSongs.Add(id);
                            break;
                        case "LastSong":
                            LastSong = value;
                            break;
                    }
                }

                Log($"Ayarlar yüklendi (ses={Volume}, karışık={Shuffle}, tekrar={Repeat}, açık={Expanded}, parça={LastSong}).");
            }
            catch (Exception ex)
            {
                Log("Ayarlar okunamadı: " + ex);
            }
        }

        internal void Save()
        {
            string temporaryPath = _settingsPath + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath));
                File.WriteAllLines(temporaryPath, new[]
                {
                    "Volume=" + Volume.ToString(CultureInfo.InvariantCulture),
                    "Shuffle=" + Shuffle,
                    "Repeat=" + Repeat,
                    "Expanded=" + Expanded,
                    "Language=" + Language,
                    "MuteGameMusic=" + MuteGameMusic,
                    "LastSong=" + LastSong
                }.Concat(HiddenPlaylists.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Select(x => "HiddenPlaylist=" + x))
                    .Concat(SongNames.Select(x => "SongName=" + Encode(x.Key) + ":" + Encode(x.Value)))
                    .Concat(HiddenSongs.Select(x => "HiddenSong=" + Encode(x))), Utf8);

                if (File.Exists(_settingsPath))
                    File.Replace(temporaryPath, _settingsPath, null);
                else
                    File.Move(temporaryPath, _settingsPath);
            }
            catch (Exception ex)
            {
                Log("Ayarlar kaydedilemedi: " + ex);
            }
        }

        private static string Encode(string value) => Convert.ToBase64String(Utf8.GetBytes(value));

        private static bool TryDecode(string value, out string decoded)
        {
            try { decoded = Utf8.GetString(Convert.FromBase64String(value)); return true; }
            catch (FormatException) { decoded = null; return false; }
        }

        internal void Log(string message)
        {
            try
            {
                string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}";
                if (line.Length > 4000)
                    line = line.Substring(0, 4000) + Environment.NewLine;

                byte[] bytes = Utf8.GetBytes(line);
                using (var log = new FileStream(_logPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite))
                {
                    if (log.Length + bytes.Length > LogLimit)
                        log.SetLength(0);
                    log.Seek(0, SeekOrigin.End);
                    log.Write(bytes, 0, bytes.Length);
                }
            }
            catch (Exception)
            {
                // A missing or unwritable module directory must not affect the game.
            }
        }
    }
}
