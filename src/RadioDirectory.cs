using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Threading.Tasks;

namespace BannerlordRadio
{
    internal static class RadioDirectory
    {
        private static readonly HttpClient Http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(6),
            MaxResponseContentBufferSize = 1024 * 1024
        };

        static RadioDirectory() => Http.DefaultRequestHeaders.UserAgent.ParseAdd(
            "BannerlordRadio/" + typeof(RadioDirectory).Assembly.GetName().Version.ToString(3));

        internal static bool ValidCountry(string value) => RadioCountryCodes.Contains(value);

        internal static async Task<(string Name, Uri Address)[]> FindAsync(string code, CancellationToken cancellation)
        {
            if (!ValidCountry(code))
                throw new ArgumentException("Use a two-letter country code.", nameof(code));
            string path = "/json/stations/bycountrycodeexact/" + code + "?hidebroken=true&order=clickcount&reverse=true&limit=50";
            try
            {
                return await ReadAsync("de1.api.radio-browser.info", path, cancellation).ConfigureAwait(false);
            }
            catch (Exception ex) when (!cancellation.IsCancellationRequested &&
                (ex is HttpRequestException || ex is TaskCanceledException))
            {
                string host = await DiscoverMirrorAsync(cancellation).ConfigureAwait(false);
                if (host == null)
                    throw;
                return await ReadAsync(host, path, cancellation).ConfigureAwait(false);
            }
        }

        private static async Task<string> DiscoverMirrorAsync(CancellationToken cancellation)
        {
            using (var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            {
                timer.CancelAfter(TimeSpan.FromSeconds(3));
                Task<string> lookup = FindMirrorAsync();
                if (await Task.WhenAny(lookup, Task.Delay(Timeout.Infinite, timer.Token)).ConfigureAwait(false) == lookup)
                    return await lookup.ConfigureAwait(false);
                cancellation.ThrowIfCancellationRequested();
                return null;
            }
        }

        private static async Task<string> FindMirrorAsync()
        {
            try
            {
                var addresses = await Dns.GetHostAddressesAsync("all.api.radio-browser.info").ConfigureAwait(false);
                foreach (var address in addresses.Take(4))
                {
                    try
                    {
                        var entry = await Dns.GetHostEntryAsync(address).ConfigureAwait(false);
                        string name = entry.HostName.TrimEnd('.');
                        if (name.EndsWith(".api.radio-browser.info", StringComparison.OrdinalIgnoreCase)
                            && !name.Equals("de1.api.radio-browser.info", StringComparison.OrdinalIgnoreCase))
                            return name;
                    }
                    catch (SocketException) { }
                }
            }
            catch (SocketException) { }
            return null;
        }

        private static async Task<(string Name, Uri Address)[]> ReadAsync(string host, string path, CancellationToken cancellation)
        {
            using (var response = await Http.GetAsync("https://" + host + path, cancellation).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                using (var stream = new MemoryStream(await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false)))
                {
                    var records = (StationRecord[])new DataContractJsonSerializer(typeof(StationRecord[])).ReadObject(stream);
                    return records.Select(record => (Name: (record.Name ?? "").Trim(), Url: record.Address ?? ""))
                        .Where(record => RadioStations.ValidName(record.Name))
                        .Select(record => (record.Name, Address: RadioStations.TryParse(record.Url, out Uri uri) ? uri : null))
                        .Where(record => record.Address != null)
                        .GroupBy(record => record.Address.AbsoluteUri, StringComparer.Ordinal)
                        .Select(group => group.First()).ToArray();
                }
            }
        }

        [DataContract]
        private sealed class StationRecord
        {
            [DataMember(Name = "name")] internal string Name { get; set; }
            [DataMember(Name = "url_resolved")] internal string Address { get; set; }
        }
    }
}
