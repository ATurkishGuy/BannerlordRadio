using System;
using System.IO;
using System.Runtime.InteropServices;

namespace BannerlordRadio
{
    internal sealed unsafe class RadioMediaReader : IDisposable
    {
        private const uint Audio = 0xfffffffd;
        private const uint StreamError = 1;
        private const uint EndOfStream = 2;
        private ISourceReader _reader;
        private bool _started;
        private bool _comInitialized;
        private bool _ended;
        private byte[] _pending = Array.Empty<byte>();
        private int _offset;
        private int _length;

        internal (int Rate, int Channels) Open(string path)
        {
            int com = CoInitializeEx(IntPtr.Zero, 0);
            if (com != unchecked((int)0x80010106))
            {
                Check(com);
                _comInitialized = true;
            }
            Check(MFStartup(0x00020070, 0));
            _started = true;
            Check(MFCreateSourceReaderFromURL(path, IntPtr.Zero, out _reader));
            _reader.SetStreamSelection(0xfffffffe, false);
            _reader.SetStreamSelection(Audio, true);

            Check(MFCreateMediaType(out IntPtr type));
            try
            {
                // IMFAttributes::SetGUID follows the first 24 COM vtable entries.
                var setGuid = Method<SetGuid>(type, 24);
                var major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
                var subtype = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
                var audio = new Guid("73647561-0000-0010-8000-00aa00389b71");
                var pcm = new Guid("00000001-0000-0010-8000-00aa00389b71");
                Check(setGuid(type, ref major, ref audio));
                Check(setGuid(type, ref subtype, ref pcm));
                var bits = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
                Check(Method<SetUInt32>(type, 21)(type, ref bits, 16));
                _reader.SetCurrentMediaType(Audio, IntPtr.Zero, type);
            }
            finally { Marshal.Release(type); }

            _reader.GetCurrentMediaType(Audio, out IntPtr actual);
            try
            {
                Check(MFCreateWaveFormatExFromMFMediaType(actual, out IntPtr format, out _, 0));
                try
                {
                    int channels = Marshal.ReadInt16(format, 2);
                    int rate = Marshal.ReadInt32(format, 4);
                    if (Marshal.ReadInt16(format, 14) != 16 || channels < 1 || channels > 2 || rate < 1)
                        throw new InvalidDataException("The source reader did not provide mono or stereo PCM16.");
                    return (rate, channels);
                }
                finally { Marshal.FreeCoTaskMem(format); }
            }
            finally { Marshal.Release(actual); }
        }

        internal int Read(short* output, int sampleCount)
        {
            int written = 0;
            int packetsWithoutAudio = 0;
            int requested = sampleCount * sizeof(short);
            while (written < requested)
            {
                if (_offset == _length)
                {
                    if (_ended)
                        break;
                    ReadPacket();
                    if (_offset == _length && !_ended && ++packetsWithoutAudio >= 64)
                        throw new InvalidDataException("The source reader stopped producing audio.");
                    continue;
                }

                packetsWithoutAudio = 0;
                int bytes = Math.Min(requested - written, _length - _offset);
                Marshal.Copy(_pending, _offset, (IntPtr)((byte*)output + written), bytes);
                _offset += bytes;
                written += bytes;
            }
            return written / sizeof(short);
        }

        private void ReadPacket()
        {
            _reader.ReadSample(Audio, 0, out _, out uint flags, out _, out IntPtr sample);
            if ((flags & StreamError) != 0)
            {
                if (sample != IntPtr.Zero)
                    Marshal.Release(sample);
                throw new InvalidDataException("The media source reported an audio stream error.");
            }
            _ended = (flags & EndOfStream) != 0;
            if (sample == IntPtr.Zero)
                return;
            try
            {
                // IMFSample inherits IMFAttributes. ConvertToContiguousBuffer is slot 41.
                Check(Method<ConvertBuffer>(sample, 41)(sample, out IntPtr buffer));
                try
                {
                    Check(Method<LockBuffer>(buffer, 3)(buffer, out IntPtr data, out _, out int bytes));
                    try
                    {
                        if (_pending.Length < bytes)
                            _pending = new byte[bytes];
                        Marshal.Copy(data, _pending, 0, bytes);
                        _offset = 0;
                        _length = bytes;
                    }
                    finally { Check(Method<UnlockBuffer>(buffer, 4)(buffer)); }
                }
                finally { Marshal.Release(buffer); }
            }
            finally { Marshal.Release(sample); }
        }

        public void Dispose()
        {
            if (_reader != null)
            {
                Marshal.ReleaseComObject(_reader);
                _reader = null;
            }
            if (_started)
            {
                MFShutdown();
                _started = false;
            }
            if (_comInitialized)
            {
                CoUninitialize();
                _comInitialized = false;
            }
        }

        private static T Method<T>(IntPtr instance, int slot) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size));
        private static void Check(int hr) => Marshal.ThrowExceptionForHR(hr);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int SetGuid(IntPtr self, ref Guid key, ref Guid value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int SetUInt32(IntPtr self, ref Guid key, uint value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int ConvertBuffer(IntPtr self, out IntPtr buffer);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int LockBuffer(IntPtr self, out IntPtr data, out int capacity, out int bytes);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int UnlockBuffer(IntPtr self);

        [DllImport("mfplat.dll")] private static extern int MFStartup(int version, int flags);
        [DllImport("mfplat.dll")] private static extern int MFShutdown();
        [DllImport("mfplat.dll")] private static extern int MFCreateMediaType(out IntPtr type);
        [DllImport("mfplat.dll")] private static extern int MFCreateWaveFormatExFromMFMediaType(IntPtr type, out IntPtr format, out int size, int flags);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int MFCreateSourceReaderFromURL(string url, IntPtr attributes, out ISourceReader reader);
        [DllImport("ole32.dll")] private static extern int CoInitializeEx(IntPtr reserved, uint mode);
        [DllImport("ole32.dll")] private static extern void CoUninitialize();

        [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISourceReader
        {
            void GetStreamSelection(uint stream, out int selected);
            void SetStreamSelection(uint stream, [MarshalAs(UnmanagedType.Bool)] bool selected);
            void GetNativeMediaType(uint stream, uint index, out IntPtr type);
            void GetCurrentMediaType(uint stream, out IntPtr type);
            void SetCurrentMediaType(uint stream, IntPtr reserved, IntPtr type);
            void SetCurrentPosition(ref Guid type, IntPtr value);
            void ReadSample(uint stream, uint control, out uint actualStream, out uint flags, out long time, out IntPtr sample);
        }
    }
}
