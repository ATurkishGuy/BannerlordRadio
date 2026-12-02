using System;
using System.Runtime.InteropServices;

namespace BannerlordRadio
{
    internal sealed unsafe class RadioVoice : IDisposable
    {
        // Native IXAudio2 and IXAudio2Voice vtable slots from xaudio2.h.
        private const int CreateSourceVoiceSlot = 5;
        private const int CreateMasteringVoiceSlot = 7;
        private const int SetVolumeSlot = 12;
        private const int DestroyVoiceSlot = 18;
        private const int StartSlot = 19;
        private const int StopSlot = 20;
        private const int SubmitSlot = 21;
        private const int DiscontinuitySlot = 23;
        private const int GetStateSlot = 25;

        private IntPtr _engine;
        private IntPtr _master;
        private IntPtr _source;
        private bool _comInitialized;
        private ChangeVolume _setVolume;
        private ReadState _getState;
        private SubmitBuffer _submit;

        internal void Open(int channels, int rate)
        {
            int com = CoInitializeEx(IntPtr.Zero, 0);
            if (com != unchecked((int)0x80010106))
            {
                Check(com);
                _comInitialized = true;
            }

            Check(XAudio2Create(out _engine, 0, 1));
            Check(Method<CreateMaster>(_engine, CreateMasteringVoiceSlot)(_engine, out _master,
                0, 0, 0, IntPtr.Zero, IntPtr.Zero, 11)); // AudioCategory_GameMedia

            var format = new WaveFormat
            {
                Format = 1,
                Channels = (ushort)channels,
                SampleRate = (uint)rate,
                BytesPerSecond = (uint)(rate * channels * sizeof(short)),
                BlockAlignment = (ushort)(channels * sizeof(short)),
                BitsPerSample = 16
            };
            Check(Method<CreateSource>(_engine, CreateSourceVoiceSlot)(_engine, out _source, ref format,
                0, 1f, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero));
            _setVolume = Method<ChangeVolume>(_source, SetVolumeSlot);
            _getState = Method<ReadState>(_source, GetStateSlot);
            _submit = Method<SubmitBuffer>(_source, SubmitSlot);
        }

        internal int BuffersQueued
        {
            get
            {
                _getState(_source, out VoiceState state, 0x100); // No sample-position query needed.
                return (int)state.BuffersQueued;
            }
        }

        internal void Enqueue(IntPtr data, int bytes)
        {
            var buffer = new AudioBuffer { Data = data, Bytes = (uint)bytes };
            Check(_submit(_source, ref buffer, IntPtr.Zero));
        }

        internal void EndStream() => Check(Method<NoArguments>(_source, DiscontinuitySlot)(_source));
        internal void SetGain(float gain) => Check(_setVolume(_source, gain, 0));
        internal void Start() => Check(Method<Transport>(_source, StartSlot)(_source, 0, 0));
        internal void Pause() => Check(Method<Transport>(_source, StopSlot)(_source, 0, 0));

        public void Dispose()
        {
            Destroy(ref _source);
            Destroy(ref _master);
            if (_engine != IntPtr.Zero)
            {
                Marshal.Release(_engine);
                _engine = IntPtr.Zero;
            }

            if (_comInitialized)
            {
                CoUninitialize();
                _comInitialized = false;
            }
        }

        private static void Destroy(ref IntPtr voice)
        {
            if (voice == IntPtr.Zero)
                return;
            Method<DestroyVoice>(voice, DestroyVoiceSlot)(voice);
            voice = IntPtr.Zero;
        }

        private static T Method<T>(IntPtr instance, int slot) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size));
        private static void Check(int hr) => Marshal.ThrowExceptionForHR(hr);

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct WaveFormat
        {
            internal ushort Format, Channels;
            internal uint SampleRate, BytesPerSecond;
            internal ushort BlockAlignment, BitsPerSample, ExtraSize;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct AudioBuffer
        {
            internal uint Flags, Bytes;
            internal IntPtr Data;
            internal uint PlayBegin, PlayLength, LoopBegin, LoopLength, LoopCount;
            internal IntPtr Context;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct VoiceState
        {
            internal IntPtr Context;
            internal uint BuffersQueued;
            internal ulong SamplesPlayed;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateMaster(IntPtr self, out IntPtr voice, uint channels, uint rate, uint flags,
            IntPtr device, IntPtr effects, int category);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateSource(IntPtr self, out IntPtr voice, ref WaveFormat format, uint flags,
            float maxRatio, IntPtr callback, IntPtr sends, IntPtr effects);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int ChangeVolume(IntPtr self, float volume, uint operationSet);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int Transport(IntPtr self, uint flags, uint operationSet);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int SubmitBuffer(IntPtr self, ref AudioBuffer buffer, IntPtr wmaBuffer);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void ReadState(IntPtr self, out VoiceState state, uint flags);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int NoArguments(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void DestroyVoice(IntPtr self);

        [DllImport("xaudio2_9.dll", ExactSpelling = true)]
        private static extern int XAudio2Create(out IntPtr engine, uint flags, uint processor);
        [DllImport("ole32.dll")] private static extern int CoInitializeEx(IntPtr reserved, uint mode);
        [DllImport("ole32.dll")] private static extern void CoUninitialize();
    }
}
