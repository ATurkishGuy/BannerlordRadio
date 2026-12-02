using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using psai.net;
using TaleWorlds.MountAndBlade;
using TaleWorlds.Engine.Options;

namespace BannerlordRadio
{
    internal interface IRadioStreamPlayer : IDisposable
    {
        void Open(string path, int volume);
        bool Update();
        void Pause();
        void Resume();
        void SetVolume(int volume);
    }

    internal sealed class RadioAudio
    {
        private const string Alias = "bannerlordradio";
        private readonly RadioStorage _storage;
        private IRadioStreamPlayer _stream;
        private string _streamFormat;
        private bool _isOpen;
        private bool _isPaused;
        private float? _vanillaVolume;
        private float _configuredMusicVolume;
        private string _path;

        internal RadioAudio(RadioStorage storage) => _storage = storage;

        internal bool IsPlaying => _isOpen && !_isPaused;
        internal bool IsPaused => _isOpen && _isPaused;
        internal bool IsConnecting => _isOpen && _stream is RadioPcmPlayer player && player.IsConnecting;

        internal bool PlayStation(Uri address)
        {
            Close();
            _path = address.AbsoluteUri;
            string ffmpeg = Path.Combine(_storage.ModulePath, "Tools", "Radio", "ffmpeg.exe");
            return PlayStream(_path, new RadioPcmPlayer(ffmpeg), "RADIO");
        }

        internal bool Play(string path)
        {
            Close();
            _path = path;
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (PlayStream(path, new RadioPcmPlayer(), extension.TrimStart('.').ToUpperInvariant()))
                return true;
            _path = path;
            if (extension == ".ogg")
                return false;
            if (extension == ".aac")
                return PlayStream(path, new RadioAacPlayer(), "AAC");

            _isOpen = Send($"open \"{path}\" type mpegvideo alias {Alias}");
            if (!_isOpen)
                return false;

            if (SetVolume(_storage.Volume) && Send($"play {Alias}"))
            {
                _storage.Log($"Çalıyor: {path} ({Status("length")} ms).");
                return true;
            }

            Close();
            return false;
        }

        private bool PlayStream(string path, IRadioStreamPlayer stream, string format)
        {
            _stream = stream;
            _streamFormat = format;
            try
            {
                _stream.Open(path, _storage.Volume);
                _isOpen = true;
                _storage.Log($"{format} açıldı: {path}");
                return true;
            }
            catch (Exception ex)
            {
                _storage.Log($"{format} açılamadı: " + path + " — " + ex.Message);
                Close();
                return false;
            }
        }

        internal bool Pause()
        {
            if (!(_stream == null ? Send($"pause {Alias}") : TryStream(() => _stream.Pause())))
                return false;

            _isPaused = true;
            _storage.Log($"Duraklatıldı: {_path}{(_stream == null ? " (" + Status("position") + " ms)" : "")}.");
            return true;
        }

        internal bool Resume()
        {
            if (!(_stream == null ? Send($"resume {Alias}") : TryStream(() => _stream.Resume())))
                return false;

            _isPaused = false;
            _storage.Log($"Sürdürüldü: {_path}{(_stream == null ? " (" + Status("position") + " ms)" : "")}.");
            return true;
        }

        internal bool PollPlaying(out bool failed)
        {
            if (_stream != null)
            {
                bool active = false;
                failed = !TryStream(() => active = _stream.Update());
                if (failed || active)
                    return active;
                _storage.Log($"{_streamFormat} çalma sona erdi: {_path}");
                return false;
            }

            string mode = Status("mode");
            failed = mode == null;
            if (string.Equals(mode, "playing", StringComparison.OrdinalIgnoreCase))
                return true;

            _storage.Log($"Çalma sona erdi ({mode ?? "MCI hatası"}): {_path} ({Status("position")} ms).");
            return false;
        }

        internal bool SetVolume(int volume)
        {
            if (_stream != null)
                return TryStream(() => _stream.SetVolume(volume));
            return !_isOpen || Send($"setaudio {Alias} volume to {(Math.Min(volume, 100) * 10).ToString(CultureInfo.InvariantCulture)}");
        }

        internal void Close()
        {
            if (_stream != null)
            {
                TryStream(() => _stream.Dispose());
                _stream = null;
            }
            else if (_isOpen)
            {
                Send($"stop {Alias}");
                if (Send($"close {Alias}"))
                    _storage.Log("MCI kapatıldı: " + _path);
            }
            _isOpen = false;
            _isPaused = false;
            _path = null;
        }

        internal void SyncVanillaMusic(bool unloading = false)
        {
            if (!unloading && (_storage.MuteGameMusic || IsPlaying) && (MBMusicManager.Current != null || _vanillaVolume.HasValue))
            {
                var music = PsaiCore.Instance;
                float volume = music.GetVolume();
                if (!_vanillaVolume.HasValue || volume > 0f)
                {
                    _vanillaVolume = volume;
                    _configuredMusicVolume = NativeOptions.GetConfig(NativeOptions.NativeOptionsType.MusicVolume);
                    music.SetVolume(0f);
                    _storage.Log($"Oyun müziği çıkışı sessiz: {volume:0.###} → {music.GetVolume():0.###}.");
                }
            }
            else if (_vanillaVolume.HasValue)
            {
                var music = PsaiCore.Instance;
                float configured = NativeOptions.GetConfig(NativeOptions.NativeOptionsType.MusicVolume);
                music.SetVolume(configured == _configuredMusicVolume ? _vanillaVolume.Value : configured);
                _vanillaVolume = null;
                _storage.Log($"Oyun müziği çıkışı geri yüklendi: {music.GetVolume():0.###}.");
            }
        }

        private bool TryStream(Action action)
        {
            try
            {
                action();
                return true;
            }
            catch (Exception ex)
            {
                _storage.Log($"{_streamFormat} oynatma hatası: " + _path + " — " + ex.Message);
                return false;
            }
        }

        private string Status(string property)
        {
            var result = new StringBuilder(128);
            return Send($"status {Alias} {property}", result) ? result.ToString() : null;
        }

        private bool Send(string command, StringBuilder result = null)
        {
            int error = MciSendString(command, result, result?.Capacity ?? 0, IntPtr.Zero);
            if (error == 0)
                return true;

            var message = new StringBuilder(256);
            MciGetErrorString(error, message, message.Capacity);
            _storage.Log($"MCI {error} ({command}, {_path}): {message}");
            return false;
        }

        [DllImport("winmm.dll", EntryPoint = "mciSendStringW", CharSet = CharSet.Unicode)]
        private static extern int MciSendString(string command, StringBuilder result, int length, IntPtr callback);

        [DllImport("winmm.dll", EntryPoint = "mciGetErrorStringW", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool MciGetErrorString(int error, StringBuilder result, int length);
    }
}
