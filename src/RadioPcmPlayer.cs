using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using static StbSharp.StbVorbis;

namespace BannerlordRadio
{
    internal sealed unsafe class RadioPcmPlayer : IRadioStreamPlayer
    {
        private readonly IntPtr[] _buffers = new IntPtr[4];
        private readonly RadioVoice _voice = new RadioVoice();
        private readonly int[] _peaks = new int[4];
        private GCHandle _compressed;
        private stb_vorbis _decoder;
        private RadioMediaReader _reader;
        private int _channels;
        private int _samplesPerBuffer;
        private int _nextBuffer;
        private int _volume;
        private float _lastGain = -1f;
        private bool _atEnd;
        private readonly string _ffmpeg;
        private RadioStationSource _station;
        private long _lastStationAudio;
        internal bool IsConnecting { get; private set; }

        internal RadioPcmPlayer(string ffmpeg = null) => _ffmpeg = ffmpeg;

        public void Open(string path, int volume)
        {
            int rate;
            if (_ffmpeg != null)
            {
                if (!File.Exists(_ffmpeg))
                    throw new FileNotFoundException("Bundled FFmpeg is missing.");
                rate = RadioStationSource.Rate;
                _channels = RadioStationSource.Channels;
                _station = new RadioStationSource(_ffmpeg, path);
                _lastStationAudio = Stopwatch.GetTimestamp();
                IsConnecting = true;
            }
            else if (Path.GetExtension(path).Equals(".ogg", StringComparison.OrdinalIgnoreCase))
            {
                byte[] source = File.ReadAllBytes(path);
                _compressed = GCHandle.Alloc(source, GCHandleType.Pinned);
                int error;
                _decoder = stb_vorbis_open_memory((byte*)_compressed.AddrOfPinnedObject(), source.Length, &error, null);
                if (_decoder == null)
                    throw new InvalidDataException($"Vorbis açılmadı ({error}).");
                var info = stb_vorbis_get_info(_decoder);
                rate = (int)info.sample_rate;
                _channels = info.channels;
            }
            else
            {
                _reader = new RadioMediaReader();
                (rate, _channels) = _reader.Open(path);
            }

            _voice.Open(_channels, rate);
            _volume = volume;
            _samplesPerBuffer = _station == null ? (rate / 2) * _channels : RadioStationSource.SamplesPerBuffer;
            for (int i = 0; i < _buffers.Length; i++)
                _buffers[i] = Marshal.AllocHGlobal(_samplesPerBuffer * sizeof(short));

            if (!Update())
                throw new InvalidDataException("Dosyada ses verisi yok.");
            _voice.Start();
        }

        public bool Update()
        {
            int queued = _voice.BuffersQueued;
            if (_atEnd)
            {
                ApplyGain(queued);
                return queued > 0;
            }

            // Buffers are consumed in submission order. Only reuse completed slots.
            for (int i = queued; i < _buffers.Length; i++)
            {
                IntPtr buffer = _buffers[_nextBuffer];
                var samples = (short*)buffer;
                int count;
                if (_station != null)
                {
                    if (!_station.TryRead(out byte[] block))
                    {
                        if (queued == 0 && (_station.Completed ||
                            Stopwatch.GetTimestamp() - _lastStationAudio > 15 * Stopwatch.Frequency))
                            throw new IOException("The station is offline or did not return audio.");
                        break;
                    }
                    Marshal.Copy(block, 0, buffer, block.Length);
                    count = block.Length / sizeof(short);
                    IsConnecting = false;
                    _lastStationAudio = Stopwatch.GetTimestamp();
                }
                else
                    count = _reader == null
                    ? stb_vorbis_get_samples_short_interleaved(_decoder, _channels, samples, _samplesPerBuffer) * _channels
                    : _reader.Read(samples, _samplesPerBuffer);
                if (count == 0)
                {
                    _atEnd = true;
                    if (queued > 0)
                        _voice.EndStream();
                    break;
                }

                int peak = 0;
                for (int j = 0; j < count; j++)
                    peak = Math.Max(peak, Math.Abs((int)samples[j]));
                _peaks[_nextBuffer] = peak;
                _nextBuffer = (_nextBuffer + 1) % _buffers.Length;
                queued++;
                ApplyGain(queued);
                _voice.Enqueue(buffer, count * sizeof(short));
            }
            ApplyGain(queued);
            return _station != null || queued > 0;
        }

        public void Pause() => _voice.Pause();
        public void Resume() => _voice.Start();
        public void SetVolume(int volume)
        {
            _volume = volume;
            ApplyGain(_voice.BuffersQueued);
        }

        private void ApplyGain(int queued)
        {
            float gain = _volume / 100f;
            if (gain > 1f)
            {
                // Leave headroom for resampling without attenuating the original level.
                int peak = 0;
                for (int i = 1; i <= queued; i++)
                    peak = Math.Max(peak, _peaks[(_nextBuffer + _buffers.Length - i) % _buffers.Length]);
                if (peak > 0)
                    gain = Math.Min(gain, Math.Max(1f, 32112f / peak));
            }

            if (gain != _lastGain)
            {
                _voice.SetGain(gain);
                _lastGain = gain;
            }
        }

        public void Dispose()
        {
            _station?.Dispose();
            _station = null;
            _voice.Dispose();
            for (int i = 0; i < _buffers.Length; i++)
            {
                if (_buffers[i] == IntPtr.Zero)
                    continue;
                Marshal.FreeHGlobal(_buffers[i]);
                _buffers[i] = IntPtr.Zero;
            }

            _reader?.Dispose();
            _reader = null;
            if (_decoder != null)
            {
                stb_vorbis_close(_decoder);
                _decoder = null;
            }
            if (_compressed.IsAllocated)
                _compressed.Free();
        }
    }
}
