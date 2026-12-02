using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace BannerlordRadio
{
    internal sealed class RadioStationSource : IDisposable
    {
        internal const int Rate = 48000;
        internal const int Channels = 2;
        internal const int SamplesPerBuffer = Rate / 10 * Channels;
        private readonly BlockingCollection<byte[]> _blocks = new BlockingCollection<byte[]>(8);
        private readonly CancellationTokenSource _cancel = new CancellationTokenSource();
        private readonly Task _worker;

        internal RadioStationSource(string ffmpeg, string url)
        {
            _worker = Task.Run(() => Fill(ffmpeg, url, _cancel.Token));
        }

        internal bool TryRead(out byte[] block) => _blocks.TryTake(out block);
        internal bool Completed => _worker.IsCompleted;

        private void Fill(string ffmpeg, string url, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using (var process = Process.Start(new ProcessStartInfo(ffmpeg)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                Arguments = "-nostdin -hide_banner -loglevel error -rw_timeout 10000000 " +
                    "-protocol_whitelist http,https,tcp,tls,crypto -i \"" + url + "\" " +
                    "-map 0:a:0 -vn -sn -dn -ac 2 -ar 48000 -f s16le pipe:1"
            }))
            using (token.Register(() =>
            {
                try { if (!process.HasExited) process.Kill(); }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }))
            {
                process.ErrorDataReceived += (_, __) => { };
                process.BeginErrorReadLine();
                Stream stream = process.StandardOutput.BaseStream;
                while (!token.IsCancellationRequested)
                {
                    byte[] block = new byte[SamplesPerBuffer * sizeof(short)];
                    int length = 0;
                    while (length < block.Length)
                    {
                        int read = stream.Read(block, length, block.Length - length);
                        if (read == 0)
                            return;
                        length += read;
                    }
                    _blocks.Add(block, token);
                }
            }
        }

        public void Dispose()
        {
            _cancel.Cancel();
            _worker.ContinueWith(task =>
            {
                _ = task.Exception;
                _blocks.Dispose();
                _cancel.Dispose();
            }, TaskScheduler.Default);
        }
    }
}
