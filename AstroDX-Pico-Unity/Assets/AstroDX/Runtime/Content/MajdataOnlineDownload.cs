using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading;

namespace AstroDX.Runtime.Content
{
    public static class MajdataOnlineDownload
    {
        private const string MajdataOrigin = "https://majdata.net";
        private const int Mebibyte = 1024 * 1024;
        private const int ChartLimit = 4 * Mebibyte;
        private const int TrackLimit = 64 * Mebibyte;
        private const int MaxRedirects = 4;
        private const int SocketTimeoutMilliseconds = 10000;
        private const int DownloadTimeoutMilliseconds = 25000;

        internal static string CoverUrl(Guid id) => $"{MajdataOrigin}/api3/api/maichart/{id:D}/image";

        internal static string JacketFileName(string path)
        {
            using var image = File.OpenRead(path);
            int a = image.ReadByte(), b = image.ReadByte();
            if (a == 0xff && b == 0xd8 && image.ReadByte() == 0xff)
                return "bg.jpg";
            if (a == 0x89 && b == 'P' && image.ReadByte() == 'N' && image.ReadByte() == 'G')
                return "bg.png";
            return null;
        }

        /// <summary>Downloads and publishes one online song. Call from a background thread.</summary>
        public static void Queue(string inboxDirectory, Guid songId, Action<int, long, long> progress = null)
        {
            string id = songId.ToString("D");
            Directory.CreateDirectory(inboxDirectory);
            string package = Path.Combine(inboxDirectory, $"majdata-{id}.adx");
            if (File.Exists(package))
                return;

            string staging = Path.Combine(inboxDirectory, ".majdata-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            try
            {
                string api = $"{MajdataOrigin}/api3/api/maichart/{id}";
                string chart = Path.Combine(staging, MaidataReader.MaidataFileName);
                Download(new Uri(api + "/chart?intent=download"), chart, ChartLimit, (bytes, total) => progress?.Invoke(0, bytes, total));

                string track = Path.Combine(staging, "track.part");
                Download(new Uri(api + "/track"), track, TrackLimit, (bytes, total) => progress?.Invoke(1, bytes, total));
                progress?.Invoke(2, 0, 0);
                string trackName = TrackName(track);
                string namedTrack = Path.Combine(staging, trackName);
                File.Move(track, namedTrack);
                MaidataReader.ReadSong(staging);
                string cover = Path.Combine(staging, "cover.part");
                string coverName = null;
                try
                {
                    Download(new Uri(CoverUrl(songId) + "?fullImage=true"), cover, 4 * 1024 * 1024, null);
                    coverName = JacketFileName(cover);
                }
                catch (Exception e) when (e is IOException or WebException or InvalidDataException)
                {
                    // A missing/offline jacket must never make a playable chart fail to import.
                }

                string pending = Path.Combine(staging, "package.part");
                using (var file = File.Open(pending, FileMode.CreateNew, FileAccess.Write))
                using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    archive.CreateEntryFromFile(chart, MaidataReader.MaidataFileName);
                    archive.CreateEntryFromFile(namedTrack, trackName, CompressionLevel.NoCompression);
                    if (coverName != null)
                        archive.CreateEntryFromFile(cover, coverName, CompressionLevel.NoCompression);
                    using var source = archive.CreateEntry("SOURCE.txt").Open();
                    byte[] text = Encoding.UTF8.GetBytes($"{MajdataOrigin}/song?id={id}\n");
                    source.Write(text, 0, text.Length);
                }

                // The closed archive and its final path share the inbox filesystem.
                try
                {
                    File.Move(pending, package);
                }
                catch (IOException) when (File.Exists(package))
                {
                    // Another request already published this song.
                }
            }
            finally
            {
                try
                {
                    Directory.Delete(staging, recursive: true);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    // A staging cleanup failure cannot invalidate a published package.
                }
            }
        }

        private static void Download(Uri uri, string destination, int limit, Action<long, long> progress)
        {
            using var deadline = new CancellationTokenSource(DownloadTimeoutMilliseconds);
            try
            {
                for (int redirects = 0; redirects <= MaxRedirects; redirects++)
                {
                    if (uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                        uri.Host is not ("majdata.net" or "cdn.majdata.net"))
                        throw new InvalidDataException("Majdata download URL must use HTTPS on an approved host.");

                    var request = (HttpWebRequest)WebRequest.Create(uri);
                    request.AllowAutoRedirect = false;
                    request.AutomaticDecompression = DecompressionMethods.None;
                    request.Timeout = SocketTimeoutMilliseconds;
                    request.ReadWriteTimeout = SocketTimeoutMilliseconds;
                    request.UserAgent = "AstroDX-OnlineImport/1.0";
                    request.Headers[HttpRequestHeader.AcceptEncoding] = "identity";

                    // Abort covers the body read as well as the initial request and headers.
                    using var abort = deadline.Token.Register(request.Abort);
                    using var response = GetResponse(request);
                    int status = (int)response.StatusCode;
                    if (status is 301 or 302 or 303 or 307 or 308)
                    {
                        string location = response.Headers[HttpResponseHeader.Location];
                        if (redirects == MaxRedirects || string.IsNullOrWhiteSpace(location) ||
                            !Uri.TryCreate(uri, location, out uri))
                            throw new InvalidDataException("Invalid Majdata download redirect chain.");
                        continue;
                    }

                    if (response.StatusCode != HttpStatusCode.OK)
                        throw new IOException($"Majdata download returned HTTP {status}.");

                    string encoding = response.ContentEncoding;
                    if (!string.IsNullOrEmpty(encoding) && !encoding.Equals("identity", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Unexpected Majdata download content encoding.");

                    long expected = response.ContentLength;
                    if (expected == 0 || expected > limit)
                        throw new InvalidDataException("Majdata download size is outside the permitted range.");

                    using var input = response.GetResponseStream();
                    using var output = File.Open(destination, FileMode.CreateNew, FileAccess.Write);
                    var buffer = new byte[64 * 1024];
                    int size = 0;
                    int lastStep = -1;
                    progress?.Invoke(0, expected);
                    while (true)
                    {
                        deadline.Token.ThrowIfCancellationRequested();
                        int count = input.Read(buffer, 0, Math.Min(buffer.Length, limit - size + 1));
                        if (count == 0)
                            break;
                        size += count;
                        if (size > limit)
                            throw new InvalidDataException("Majdata download exceeded the permitted size.");
                        output.Write(buffer, 0, count);
                        int step = expected > 0 ? (int)(100L * size / expected) : size / (256 * 1024);
                        if (step != lastStep)
                        {
                            lastStep = step;
                            progress?.Invoke(size, expected);
                        }
                    }

                    deadline.Token.ThrowIfCancellationRequested();
                    if (size == 0 || (expected >= 0 && size != expected))
                        throw new InvalidDataException("Majdata download is empty or incomplete.");
                    return;
                }
            }
            catch (WebException error) when (error.Status == WebExceptionStatus.Timeout)
            {
                throw new IOException("Majdata download timed out.", error);
            }
            catch (Exception error) when (deadline.IsCancellationRequested)
            {
                throw new IOException("Majdata download timed out.", error);
            }
        }

        private static HttpWebResponse GetResponse(HttpWebRequest request)
        {
            try
            {
                return (HttpWebResponse)request.GetResponse();
            }
            catch (WebException error) when (error.Response is HttpWebResponse response)
            {
                return response;
            }
        }

        private static string TrackName(string path)
        {
            using var reader = new BinaryReader(File.OpenRead(path));
            byte[] header = reader.ReadBytes(12);
            if (header.Length >= 4 && header[0] == 'O' && header[1] == 'g' && header[2] == 'g' && header[3] == 'S')
                return "track.ogg";
            if (header.Length >= 12 && header[0] == 'R' && header[1] == 'I' && header[2] == 'F' && header[3] == 'F' &&
                header[8] == 'W' && header[9] == 'A' && header[10] == 'V' && header[11] == 'E')
                return "track.wav";
            if ((header.Length >= 3 && header[0] == 'I' && header[1] == 'D' && header[2] == '3') ||
                (header.Length >= 4 && header[0] == 0xff && (header[1] & 0xe6) == 0xe2 &&
                 (header[1] & 0x18) != 0x08 && (header[2] & 0xf0) != 0xf0 && (header[2] & 0x0c) != 0x0c))
                return "track.mp3";

            throw new InvalidDataException("Majdata track has an unsupported audio format.");
        }
    }
}
