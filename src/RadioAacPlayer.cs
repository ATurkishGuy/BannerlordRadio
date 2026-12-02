using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace BannerlordRadio
{
    // MFPlay reads ADTS AAC directly through the Windows Media Foundation source.
    internal sealed class RadioAacPlayer : IRadioStreamPlayer
    {
        private readonly Events _events = new Events();
        private IMediaPlayer _player;
        private long _deadline;
        private bool _started;
        private int _volume;

        public void Open(string path, int volume)
        {
            Marshal.ThrowExceptionForHR(MFPCreateMediaPlayer(null, false, 1, _events, IntPtr.Zero, out _player));
            _volume = volume;
            _player.CreateMediaItemFromURL(path, true, UIntPtr.Zero, out IntPtr item);
            try
            {
                _deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 10;
                _player.SetMediaItem(item);
            }
            finally
            {
                Marshal.Release(item);
            }
        }

        public bool Update()
        {
            Marshal.ThrowExceptionForHR(Volatile.Read(ref _events.Error));
            if (Volatile.Read(ref _events.Ended))
                return false;

            if (!_started && Volatile.Read(ref _events.Ready))
            {
                _player.SetVolume(Math.Min(_volume, 100) / 100f);
                _player.Play();
                _started = true;
            }

            if (!_started && Stopwatch.GetTimestamp() >= _deadline)
                throw new TimeoutException("AAC did not become ready.");

            return true;
        }

        public void Pause()
        {
            if (_started)
                _player.Pause();
        }

        public void Resume()
        {
            if (_started)
                _player.Play();
            else
                _deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 10;
        }

        public void SetVolume(int volume)
        {
            _volume = volume;
            if (_started)
                _player.SetVolume(Math.Min(volume, 100) / 100f);
        }

        public void Dispose()
        {
            var player = _player;
            _player = null;
            if (player == null)
                return;

            try
            {
                player.Shutdown();
            }
            finally
            {
                Marshal.ReleaseComObject(player);
            }
        }

        [DllImport("mfplay.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern int MFPCreateMediaPlayer(
            string url, [MarshalAs(UnmanagedType.Bool)] bool startPlayback, uint options,
            IMediaPlayerEvents callback, IntPtr videoWindow, out IMediaPlayer player);

        [ComVisible(true), Guid("766C8FFB-5FDB-4FEA-A28D-B912996F51BD")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMediaPlayerEvents
        {
            [PreserveSig] void OnMediaPlayerEvent(IntPtr header);
        }

        [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
        private sealed class Events : IMediaPlayerEvents
        {
            internal int Error;
            internal bool Ready;
            internal bool Ended;

            public void OnMediaPlayerEvent(IntPtr header)
            {
                int result = Marshal.ReadInt32(header, sizeof(int));
                if (result < 0)
                    Interlocked.CompareExchange(ref Error, result, 0);

                int eventType = Marshal.ReadInt32(header);
                if (eventType == 6) // MFP_EVENT_TYPE_MEDIAITEM_SET
                    Volatile.Write(ref Ready, true);
                else if (eventType == 11) // MFP_EVENT_TYPE_PLAYBACK_ENDED
                    Volatile.Write(ref Ended, true);
            }
        }

        // Methods follow the IMFPMediaPlayer vtable in the Windows SDK.
        [ComImport, Guid("A714590A-58AF-430A-85BF-44F5EC838D85")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMediaPlayer
        {
            void Play();
            void Pause();
            void Stop();
            void FrameStep();
            void SetPosition(ref Guid type, IntPtr position);
            void GetPosition(ref Guid type, IntPtr position);
            void GetDuration(ref Guid type, IntPtr duration);
            void SetRate(float rate);
            void GetRate(out float rate);
            void GetSupportedRates(int forward, out float slowest, out float fastest);
            void GetState(out int state);
            void CreateMediaItemFromURL([MarshalAs(UnmanagedType.LPWStr)] string url,
                [MarshalAs(UnmanagedType.Bool)] bool synchronous, UIntPtr userData, out IntPtr item);
            void CreateMediaItemFromObject(IntPtr source, int synchronous, UIntPtr userData, out IntPtr item);
            void SetMediaItem(IntPtr item);
            void ClearMediaItem();
            void GetMediaItem(out IntPtr item);
            void GetVolume(out float volume);
            void SetVolume(float volume);
            void GetBalance(out float balance);
            void SetBalance(float balance);
            void GetMute(out int mute);
            void SetMute(int mute);
            void GetNativeVideoSize(IntPtr size, IntPtr aspectRatio);
            void GetIdealVideoSize(IntPtr min, IntPtr max);
            void SetVideoSourceRect(IntPtr rect);
            void GetVideoSourceRect(IntPtr rect);
            void SetAspectRatioMode(uint mode);
            void GetAspectRatioMode(out uint mode);
            void GetVideoWindow(out IntPtr window);
            void UpdateVideo();
            void SetBorderColor(uint color);
            void GetBorderColor(out uint color);
            void InsertEffect(IntPtr effect, int optional);
            void RemoveEffect(IntPtr effect);
            void RemoveAllEffects();
            void Shutdown();
        }
    }
}

