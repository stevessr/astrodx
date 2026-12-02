using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading;

namespace AstroDX.Runtime.Content
{
    /// <summary>
    ///     Downloads community charts straight from the shops that publish direct file links
    ///     (TaloBot's chart repo, INOTE's /adxcs + chart CDN, AWMC's /s/{id} files). The output is
    ///     the same .adx ZIP layout the browser flow produces, so the existing Inbox import handles
    ///     the result unchanged. Every URL is HTTPS on an approved host; sizes are capped and every
    ///     archive is re-validated before it reaches the Inbox.
    /// </summary>
    internal static class CommunityChartDownload
    {
        internal const string UserAgent = "AstroDX-OnlineImport/1.0";
        const int MaxRedirects = 4;
        const int SocketTimeoutMilliseconds = 60000; // large single-song archives over slow links
        const int FileTimeoutMilliseconds = 600000; // hard cap: large single-song archives on slow links
        const long FileLimit = 128L * 1024 * 1024;
        const long PackageLimit = 256L * 1024 * 1024;

        /// <summary>Hosts the game is allowed to pull chart data from.</summary>
        static readonly string[] ApprovedHosts =
        {
            "cnb.cool",                     // TaloBot chart repo
                        "adxdls.saop.cc",               // INOTE maidata
            "astrodx-charts.saop.cc",       // INOTE audio/covers (per-group CDN)
            "astrodx-charts-g400s.saop.cc", // INOTE mirror
            "download.wmc.pub",             // AWMC song files
            "when.axql.love",               // CNB raw target: TaloBot chart archives and AWMC single-song archives
        };

        /// <summary>Downloads one chart and publishes an .adx archive into the online Inbox.</summary>
        /// <param name="inboxDirectory">The Online Inbox directory.</param>
        /// <param name="entry">The catalog entry to fetch.</param>
        /// <param name="progress">(stage, received, total) — stage 0 chart, 1 audio.</param>
        public static string Queue(string inboxDirectory, OnlineCatalog.Entry entry,
            Action<int, long, long> progress = null)
        {
            if (entry.Plan == OnlineCatalog.DownloadPlan.None || string.IsNullOrEmpty(entry.DownloadUrl))
                throw new InvalidDataException("Chart has no direct download: " + entry.Title);

            Directory.CreateDirectory(inboxDirectory);
            string package = Path.Combine(inboxDirectory, "community-" + PackageName(entry.Key) + ".adx");
            if (File.Exists(package))
                return package;

            string staging = Path.Combine(inboxDirectory, "." + PackageName(entry.Key) + ".staging");
            Directory.CreateDirectory(staging);
            try
            {
                switch (entry.Plan)
                {
                    case OnlineCatalog.DownloadPlan.Archive:
                    case OnlineCatalog.DownloadPlan.ShopArchive:
                        FetchToFile(new Uri(entry.DownloadUrl), Path.Combine(staging, "package.adx"),
                            PackageLimit, (received, total) => progress?.Invoke(0, received, total));
                        AppendSourceMarker(Path.Combine(staging, "package.adx"), entry.Key);
                        Publish(staging, "package.adx", package);
                        break;

                    case OnlineCatalog.DownloadPlan.MaidataTrack:
                        // DownloadUrl carries "maidata|track" — two files that get zipped into an .adx.
                        int split = entry.DownloadUrl.IndexOf('|');
                        if (split <= 0 || split + 1 >= entry.DownloadUrl.Length)
                            throw new InvalidDataException("INOTE download plan is missing its file pair.");
                        string maidata = Path.Combine(staging, "maidata.txt");
                        FetchToFile(new Uri(entry.DownloadUrl.Substring(0, split)), maidata, 4 * 1024 * 1024,
                            (received, total) => progress?.Invoke(0, received, total));
                        string track = Path.Combine(staging, "track.mp3");
                        FetchToFile(new Uri(entry.DownloadUrl.Substring(split + 1)), track, FileLimit,
                            (received, total) => progress?.Invoke(1, received, total));
                        string archive = Path.Combine(staging, "package.adx");
                        string cover = Path.Combine(staging, "cover.part");
                        string coverName = null;
                        if (!string.IsNullOrEmpty(entry.CoverUrl))
                        {
                            try
                            {
                                FetchToFile(new Uri(entry.CoverUrl), cover, 4 * 1024 * 1024, null);
                                coverName = MajdataOnlineDownload.JacketFileName(cover);
                            }
                            catch (Exception error) when (error is IOException or WebException or InvalidDataException)
                            {
                                // Cover failures do not block chart imports.
                            }
                        }
                        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
                        {
                            zip.CreateEntryFromFile(maidata, "maidata.txt");
                            zip.CreateEntryFromFile(track, "track.mp3");
                            if (coverName != null)
                                zip.CreateEntryFromFile(cover, coverName);
                            using var marker = zip.CreateEntry("SOURCE.txt").Open();
                            byte[] text = Encoding.UTF8.GetBytes(
                                ContentStorage.CommunitySourcePrefix + entry.Key + "\n" + entry.BrowserUrl + "\n");
                            marker.Write(text, 0, text.Length);
                        }
                        Publish(staging, "package.adx", package);
                        break;

                    default:
                        throw new InvalidDataException("Unsupported download plan: " + entry.Plan);
                }
                return package;
            }
            finally
            {
                try { Directory.Delete(staging, recursive: true); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        }

        /// <summary>Turns a catalog key into a file name that is safe on every platform.</summary>
        internal static string PackageName(string key)
        {
            var text = new StringBuilder(key.Length);
            foreach (char c in key)
                text.Append(c == '/' || c == ':' || c == '\\' ? '_' : c);
            return text.ToString();
        }

        /// <summary>Appends the community key marker to an already-built archive.</summary>
        static void AppendSourceMarker(string archive, string key)
        {
            string markerText = ContentStorage.CommunitySourcePrefix + key + "\n";
            using var zip = ZipFile.Open(archive, ZipArchiveMode.Update);

            var existing = zip.GetEntry("SOURCE.txt");
            existing?.Delete();
            WriteMarker(zip, "SOURCE.txt", markerText);

            // TaloBot wraps the song in a top-level folder ("True Love Song/maidata.txt"), and
            // the installer treats that folder as the song root. A marker only at the archive root
            // is therefore discarded, so the validator cannot match the requested shop key.
            var songFolders = new List<string>(2);
            foreach (var entry in zip.Entries)
            {
                int slash = entry.FullName.IndexOf('/');
                if (slash <= 0)
                    continue;
                string folder = entry.FullName.Substring(0, slash);
                if (folder.Equals("__MACOSX", StringComparison.OrdinalIgnoreCase) || songFolders.Contains(folder))
                    continue;
                if (zip.GetEntry(folder + "/maidata.txt") != null)
                    songFolders.Add(folder);
            }

            foreach (string folder in songFolders)
            {
                string path = folder + "/SOURCE.txt";
                var nested = zip.GetEntry(path);
                nested?.Delete();
                WriteMarker(zip, path, markerText);
            }
        }

        static void WriteMarker(ZipArchive zip, string path, string text)
        {
            using var stream = zip.CreateEntry(path).Open();
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            stream.Write(bytes, 0, bytes.Length);
        }

        /// <summary>Writes the community key marker that installed-song tracking reads back.</summary>
        static void WriteSourceMarker(string staging, string key)
        {
            // The marker is what InstalledCommunitySongs and ImportOnlinePackages read back, so it
            // matches ContentStorage.OnlineSongSource exactly: CommunitySourcePrefix + key.
            File.WriteAllText(Path.Combine(staging, "SOURCE.txt"),
                ContentStorage.CommunitySourcePrefix + key + "\n",
                new UTF8Encoding(false));
        }

        /// <summary>Validates and publishes the staged archive; rejects files that are not ZIP archives.</summary>
        static void Publish(string staging, string stagedName, string package)
        {
            string staged = Path.Combine(staging, stagedName);
            using (var probe = ZipFile.OpenRead(staged))
                if (probe.Entries.Count == 0)
                    throw new InvalidDataException("Downloaded chart archive is empty.");
            File.Move(staged, package);
        }

        static void FetchToFile(Uri uri, string destination, long limit, Action<long, long> progress)
        {
            bool directMai2 = CommunityChartCatalog.IsMai2Origin(uri);
            using var deadline = new CancellationTokenSource(FileTimeoutMilliseconds);
            try
            {
                for (int redirects = 0; redirects <= MaxRedirects; redirects++)
                {
                    bool mai2 = CommunityChartCatalog.IsMai2Origin(uri);
                    if (directMai2 && !mai2)
                        throw new InvalidDataException("Mai2 archive redirect left the approved origin.");
                    if (!mai2 && (uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                        Array.IndexOf(ApprovedHosts, uri.Host) < 0))
                        throw new InvalidDataException("Chart download URL must use HTTPS on an approved host: " + uri.Host);

                    var request = (HttpWebRequest)WebRequest.Create(uri);
                    if (directMai2) request.Proxy = null;
                    request.AllowAutoRedirect = false;
                    request.AutomaticDecompression = DecompressionMethods.None;
                    request.Timeout = SocketTimeoutMilliseconds;
                    request.ReadWriteTimeout = SocketTimeoutMilliseconds;
                    request.UserAgent = UserAgent;
                    request.Headers[HttpRequestHeader.AcceptEncoding] = "identity";

                    using var abort = deadline.Token.Register(request.Abort);
                    using var response = GetResponse(request);
                    if (response.StatusCode is HttpStatusCode.Moved or HttpStatusCode.Redirect ||
                        response.StatusCode == HttpStatusCode.SeeOther ||
                        response.StatusCode == HttpStatusCode.TemporaryRedirect ||
                        response.StatusCode == (HttpStatusCode)308)
                    {
                        string location = response.Headers[HttpResponseHeader.Location];
                        if (redirects == MaxRedirects || string.IsNullOrWhiteSpace(location) ||
                            !Uri.TryCreate(uri, location, out uri))
                            throw new InvalidDataException("Invalid chart download redirect chain.");
                        continue;
                    }

                    if (response.StatusCode != HttpStatusCode.OK)
                        throw new IOException($"Chart download returned HTTP {(int)response.StatusCode}.");

                    string encoding = response.ContentEncoding;
                    if (!string.IsNullOrEmpty(encoding) && !encoding.Equals("identity", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Unexpected chart download content encoding.");

                    long expected = response.ContentLength;
                    if (expected > limit)
                        throw new InvalidDataException("Chart download size is outside the permitted range.");

                    using var input = response.GetResponseStream();
                    using var output = File.Create(destination);
                    var buffer = new byte[64 * 1024];
                    long received = 0;
                    int read;
                    while ((read = input.Read(buffer, 0, buffer.Length)) != 0)
                    {
                        received += read;
                        if (received > limit)
                            throw new InvalidDataException("Chart download exceeded the size limit.");
                        output.Write(buffer, 0, read);
                        progress?.Invoke(received, expected);
                    }
                    if (expected >= 0 && received != expected)
                        throw new IOException("Chart download is incomplete.");
                    return;
                }
                throw new InvalidDataException("Chart download redirect loop.");
            }
            catch (Exception error) when (deadline.IsCancellationRequested)
            {
                throw new IOException("Chart download timed out.", error);
            }
        }

        static HttpWebResponse GetResponse(HttpWebRequest request)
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
    }
}
