using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using UnityEngine;

namespace AstroDX.Runtime.Content
{
	/// <summary>
	///     Listings of the community shops that hand their files out on their own web pages: INOTE,
	///     AWMC-MaiArchive and TaloBot.
	///     <para>
	///     INOTE renders every chart into one page; its embedded catalog data carries all 1900+ of them,
	///     while the visible cards only cover the first screen. AWMC's pages sit behind an anti-automation
	///     guard, so its song index (the JSON feed the page itself loads) is fetched instead. TaloBot
	///     publishes its index as data/music_data_extended.json. Every loader was verified against the
	///     live listings at the time of writing; a shop that changes its page shape fails loudly and the
	///     menu falls back to that shop's browser entry.
	///     </para>
	///     <para>
	///     A listing that cannot be read throws; the menu then keeps offering that shop's browser entry
	///     alone, which still downloads the chart.
	///     </para>
	/// </summary>
	internal static class CommunityChartCatalog
	{
		/// <summary>INOTE chart archive; a chart page is <c>/en/charts/{slug}</c>.</summary>
		internal const string Inote = "https://adxdls.saop.cc/en/charts";
		internal const string InoteHost = "https://adxdls.saop.cc";

		/// <summary>AWMC-MaiArchive; a chart page is <c>/en/song/{shortid}</c>.</summary>
		internal const string Wmc = "https://download.wmc.pub/en/";

		/// <summary>TaloBot; a chart is opened by its site search, <c>/?q={term}</c>.</summary>
		internal const string Talo = "https://adx.talobot.top/";

		const string WmcFeedUrl = "https://download.wmc.pub/cdn/v1/data/songs";
		// The download endpoint is mounted at the host root, not under the localized page prefix
		// that builds the browsing URLs (/en/...): asking /en/api/download/... answers 404.
		const string WmcApi = "https://download.wmc.pub/";
		const int Limit = 32 * 1024 * 1024;
		const int TotalTimeoutMilliseconds = 60000;
		const int SocketTimeoutMilliseconds = 20000;
		const int MaxRedirects = 4;

		static readonly TimeSpan ParseTimeout = TimeSpan.FromSeconds(2);


		[Serializable]
		sealed class TaloFeed { public TaloSong[] songs; }
		[Serializable]
		sealed class TaloSong
		{
			public string id, title, type, _chartFile;
			public bool _isOrphan;
			public string[] level;
			public TaloInfo basic_info;
		}
		[Serializable]
		sealed class TaloInfo { public string artist; }

		[Serializable]
		sealed class WmcFeed { public WmcEntry[] entries; }
		[Serializable]
		sealed class WmcEntry { public string title, displayName, artist, shortid, versionFolder, folderName, image; internal OnlineCatalog.Difficulty[] ParsedLevels; }

		internal const string TaloCharts = "https://cnb.cool/sulieripple/mai-charts/-/git/raw/main/charts/";

		/// <summary>Reads TaloBot's song index; each chart downloads straight from the shop's chart repo.</summary>
		internal static IReadOnlyList<OnlineCatalog.Entry> LoadTalo() =>
			RequireSongs(BindTalo(JsonUtility.FromJson<TaloFeed>("{\"songs\":" + Fetch(Talo + "data/music_data_extended.json") + "}")));

		/// <summary>Reads INOTE's listing, which embeds the whole catalog in its page JSON data.</summary>
		internal static IReadOnlyList<OnlineCatalog.Entry> LoadInote() =>
			RequireSongs(BindInote(JsonUtility.FromJson<InotePayload>(ExtractInoteCatalog(Fetch(Inote))), InoteSpecs));

		/// <summary>
		///     Pulls the catalog object out of the page's flight chunk, the script the server fills with the whole
		///     chart list. The chunk is a JSON string literal, so it is decoded first and the entries object is then
		///     cut out with a brace scan for JsonUtility.
		/// </summary>
		/// </summary>
		internal static string ExtractInoteCatalog(string html)
		{
			int key = html.IndexOf(InoteKeyRaw, StringComparison.Ordinal);
			if (key < 0)
				throw new InvalidDataException("INOTE catalog payload not found.");
			// The page embeds the chart list as a JSON string inside one flight chunk script. Decode
			// that string, then cut out the entries object with a brace scan so JsonUtility sees only
			// the object it can map.
			int push = html.LastIndexOf("push([1,\"", key, StringComparison.Ordinal);
			if (push < 0)
				throw new InvalidDataException("INOTE catalog payload not found.");
			// The chunk is push([1, followed by a JSON string literal holding the label and the body.
			// That literal opens at the first quote after the comma (the label 2d: is not quoted on the
			// page), so the decode starts right there and ends at the literal's own unescaped quote.
			int open = html.IndexOf(Quote, push + 8);
			if (open < 0)
				throw new InvalidDataException("INOTE catalog payload is truncated.");
			var text = new StringBuilder(4096);
			for (int i = open + 1; i < html.Length; i++)
			{
				char c = html[i];
				if (c == '\\' && i + 1 < html.Length)
				{
					char next = html[++i];
					text.Append(next switch
					{
						'n' => '\n',
						't' => '\t',
						'r' => '\r',
						'"' => '"',
						'\\' => '\\',
						'/' => '/',
						_ => next,
					});
					continue;
				}
				if (c == '"')
					break;
				text.Append(c);
			}
			string json = text.ToString();
			int entries = json.IndexOf(InoteKey, StringComparison.Ordinal);
			if (entries < 0)
				throw new InvalidDataException("INOTE catalog payload not found.");
			int depth = 0;
			for (int i = entries; i < json.Length; i++)
			{
				char c = json[i];
				if (c == '{') depth++;
				else if (c == '}' && --depth == 0)
					return json.Substring(entries, i - entries + 1);
			}
			throw new InvalidDataException("INOTE catalog payload is truncated.");
		}

		// The escaped form of the catalog key as it appears in the page and in the decoded chunk.
		// The page serves the catalog chunk inside a JSON string literal, so its quotes arrive escaped
		// (backslash + quote) and only become plain quotes once the chunk is decoded. Both forms are
		// built at runtime so strings inlined at the call sites cannot be confused with them.
		const char Quote = (char)34;
		const char Backslash = (char)92;
		static readonly string InoteKey = new string(new[] { '{', Quote, 'e', 'n', 't', 'r', 'i', 'e', 's', Quote, ':', '[' });
		static readonly string InoteKeyRaw = new string(new[] { '{', Backslash, Quote, 'e', 'n', 't', 'r', 'i', 'e', 's', Backslash, Quote, ':', '[' });

		static readonly Regex InoteSlug = new(@"\A[0-9]{1,12}\z", RegexOptions.CultureInvariant, ParseTimeout);
		// specs.json keys are either the numeric slug or the full chart id ("100017-future"); both
		// shapes must survive the top-level scan or every newer chart stays browser-only.
		static readonly Regex InoteSpecKey = new(@"\A[0-9]{1,12}(?:-[a-z0-9]+)*\z", RegexOptions.CultureInvariant, ParseTimeout);

		[Serializable]
		sealed class InotePayload { public InoteEntry[] entries; }
		[Serializable]
		sealed class InoteDiff
		{
			public int slot;
			public string name, level, designer;
		}

		[Serializable]
		sealed class InoteEntry
		{
			public string id, slug, title, artist;
			public InoteDiff[] difficulties;
			public InoteMedia media;
		}
		[Serializable]
		sealed class InoteMedia { public string cover_url; }

		/// <summary>Reads AWMC's song index feed, the list the site's own download view shows.</summary>
		internal static IReadOnlyList<OnlineCatalog.Entry> LoadWmc() =>
			RequireSongs(ParseWmc(Fetch(WmcFeedUrl)));

		static readonly Regex WmcId = new(@"\A[0-9]{1,12}\z", RegexOptions.CultureInvariant, ParseTimeout);

		/// <summary>Follows one redirect chain and reads the body into memory.</summary>
		internal const string Mai2Origin = "https://dw.moant.cn:34225";
		internal const string Mai2Site = Mai2Origin + "/onecat/#/official";
		internal static bool IsMai2Origin(Uri uri) => uri.Scheme == Uri.UriSchemeHttps &&
			uri.Host == "dw.moant.cn" && uri.Port == 34225 && uri.UserInfo.Length == 0;

		[Serializable]
		sealed class Mai2Feed { public bool success; public TaloSong[] data; }

		internal static IReadOnlyList<OnlineCatalog.Entry> LoadMai2() =>
			RequireSongs(ParseMai2(Fetch(Mai2Origin + "/api/getMusicData", directMai2: true)));

		internal static IReadOnlyList<OnlineCatalog.Entry> ParseMai2(string json)
		{
			var feed = JsonUtility.FromJson<Mai2Feed>(json);
			var entries = new List<OnlineCatalog.Entry>();
			var seen = new HashSet<string>(StringComparer.Ordinal);
			if (feed?.success != true) return entries;
			foreach (var song in feed.data ?? Array.Empty<TaloSong>())
			{
				if (song?.id == null || !WmcId.IsMatch(song.id) || !seen.Add(song.id) ||
				    string.IsNullOrWhiteSpace(song.title))
					continue;
				string query = "musicId=" + song.id;
				entries.Add(OnlineCatalog.Entry.Catalog("mai2:" + song.id, song.title.Trim(),
					song.basic_info?.artist ?? "", Mai2Site, OnlineCatalog.DownloadPlan.ShopArchive,
					Mai2Origin + "/api/downloadMusic?" + query + "&adx=1", TaloLevels(song.level))
					.WithCover(Mai2Origin + "/api/chartFile?" + query + "&file=bg.png"));
			}
			return entries;
		}

		static string Fetch(string url, bool directMai2 = false)
		{
			var deadline = new CancellationTokenSource(TotalTimeoutMilliseconds);
			var uri = new Uri(url);
			try
			{
				for (int redirects = 0; redirects <= MaxRedirects; redirects++)
				{
					if (directMai2 && !IsMai2Origin(uri))
						throw new InvalidDataException("Mai2 catalog redirect left the approved origin.");
					var request = (HttpWebRequest)WebRequest.Create(uri);
					if (directMai2) request.Proxy = null;
					request.AllowAutoRedirect = false;
					request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
					request.Timeout = request.ReadWriteTimeout = SocketTimeoutMilliseconds;
					request.UserAgent = "AstroDX-OnlineImport/1.0";
					using var abort = deadline.Token.Register(request.Abort);
					using var response = Get(request);
					int status = (int)response.StatusCode;
					if (status is 301 or 302 or 303 or 307 or 308)
					{
						string location = response.Headers[HttpResponseHeader.Location];
						if (redirects == MaxRedirects || string.IsNullOrWhiteSpace(location) ||
						    !Uri.TryCreate(uri, location, out uri))
							throw new InvalidDataException("Invalid chart catalog redirect chain.");
						continue;
					}

					if (status != 200 || response.ContentLength > Limit)
						throw new InvalidDataException("Unexpected chart catalog response.");
					using var input = response.GetResponseStream();
					using var body = new MemoryStream();
					var buffer = new byte[16384];
					int read;
					while ((read = input.Read(buffer, 0, buffer.Length)) != 0)
					{
						if (body.Length + read > Limit)
							throw new InvalidDataException("Chart catalog exceeds size limit.");
						body.Write(buffer, 0, read);
					}
					deadline.Token.ThrowIfCancellationRequested();
					return Encoding.UTF8.GetString(body.ToArray());
				}
				throw new InvalidDataException("Invalid chart catalog redirect chain.");
			}
			catch (Exception error) when (deadline.IsCancellationRequested)
			{
				throw new IOException("Chart catalog download timed out.", error);
			}
			finally
			{
				deadline.Dispose();
			}
		}

		static HttpWebResponse Get(HttpWebRequest request)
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

		static string First(string value) =>
			string.IsNullOrWhiteSpace(value) ? null : Decode(value.Trim());

		/// <summary>
		///     Undoes the HTML character references the shops leave in their titles and artists.
		///     <para>
		///     INOTE ships its table as server-rendered markup, so a title such as <c>LOVE &amp; JOY</c>
		///     arrives escaped. Only the handful of named references those fields actually carry is
		///     mapped, plus numeric ones; an unknown reference is left untouched rather than dropped.
		///     </para>
		/// </summary>
		static string Decode(string value)
		{
			if (value.IndexOf('&') < 0)
				return value;
			value = value.Replace("&amp;", "&").Replace("&#39;", "'").Replace("&apos;", "'")
				.Replace("&quot;", (char)34 + string.Empty).Replace("&lt;", "<").Replace("&gt;", ">")
				.Replace("&nbsp;", " ");
			return value;
		}

		/// <summary>TaloBot chart files drop the characters Windows forbids in a file name.</summary>
		static string Sanitize(string value)
		{
			string Forbidden = "<>:" + (char)34 + "/" + (char)92 + "|?*";
			var text = new StringBuilder(value.Trim().Length);
			foreach (char c in value.Trim())
				if (Forbidden.IndexOf(c) < 0)
					text.Append(c);
			return text.ToString();
		}

		/// <summary>Test hook: parse one INOTE page's embedded catalog payload.</summary>
		internal static IReadOnlyList<OnlineCatalog.Entry> ParseInotePage(string page) =>
			ParseInotePage(page, InoteSpecs);

		/// <summary>Test hook: parse a page against a caller-supplied spec table instead of the live one.</summary>
		internal static IReadOnlyList<OnlineCatalog.Entry> ParseInotePage(string page,
			IReadOnlyDictionary<string, InoteSpec> specs) =>
			BindInote(JsonUtility.FromJson<InotePayload>(ExtractInoteCatalog(page)), specs);

		/// <summary>Test hook: parse TaloBot's index JSON (a bare array).</summary>
		internal static IReadOnlyList<OnlineCatalog.Entry> ParseTalo(string json) =>
			BindTalo(JsonUtility.FromJson<TaloFeed>("{\"songs\":" + json + "}"));

		/// <summary>Test hook: parse AWMC's song index JSON (a bare array).</summary>
		internal static IReadOnlyList<OnlineCatalog.Entry> ParseWmc(string json) =>
			BindWmcPayload(json);

		static Dictionary<string, InoteSpec> _inoteSpecs;
		static readonly Dictionary<string, InoteSpec> EmptyInoteSpecs = new(StringComparer.Ordinal);

		/// <summary>
		///     INOTE's per-chart file table: maidata.txt on this host plus track/bg/pv on the per-group
		///     CDN, keyed by chart slug or full id. JsonUtility cannot map a dictionary, so the top-level
		///     keys are found with a targeted scan. A failed fetch is not cached, so selecting the shop
		///     again retries instead of leaving every chart on the browser fallback for the session.
		/// </summary>
		static IReadOnlyDictionary<string, InoteSpec> InoteSpecs
		{
			get
			{
				if (_inoteSpecs != null) return _inoteSpecs;

				var parsed = new Dictionary<string, InoteSpec>(StringComparer.Ordinal);
				try
				{
					string json = Fetch(InoteHost + "/charts/specs.json");
					int i = 0;
					while ((i = json.IndexOf(Quote, i)) >= 0)
					{
						int close = json.IndexOf(Quote, i + 1);
						if (close < 0) break;
						string slug = json.Substring(i + 1, close - i - 1);
						if (slug.Length > 0 && InoteSpecKey.IsMatch(slug) &&
						    close + 1 < json.Length && json[close + 1] == ':')
						{
							int open = json.IndexOf('{', close + 1);
							if (open < 0) break;
							int depth = 0, end = -1;
							for (int p = open; p < json.Length; p++)
							{
								char c = json[p];
								if (c == '{') depth++;
								else if (c == '}' && --depth == 0) { end = p; break; }
							}
							if (end < 0) break;
							var spec = JsonUtility.FromJson<InoteSpec>(json.Substring(open, end - open + 1));
							if (spec?.files != null) parsed[slug] = spec;
							i = end + 1;
						}
						else
						{
							i = close + 1;
						}
					}
				}
				catch (Exception error) when (error is IOException or WebException or InvalidDataException or ArgumentException)
				{
					// The table only enables direct downloads; without it every entry stays browser-only
					// for this attempt. Returning the empty table without caching lets the next shop visit retry.
					return EmptyInoteSpecs;
				}

				if (parsed.Count == 0)
					return EmptyInoteSpecs;
				_inoteSpecs = parsed;
				return _inoteSpecs;
			}
		}

		[Serializable]
		internal sealed class InoteSpec
		{
			public string dir, groupDir, genreDir;
			public InoteSpecFile[] files;
		}
		[Serializable]
		internal sealed class InoteSpecFile
		{
			public string name, url;
			public long bytes;
		}

		static IReadOnlyList<OnlineCatalog.Entry> BindInote(InotePayload payload,
			IReadOnlyDictionary<string, InoteSpec> specs)
		{
			var songs = new List<OnlineCatalog.Entry>();
			var seen = new HashSet<string>(StringComparer.Ordinal);
			foreach (var entry in payload?.entries ?? Array.Empty<InoteEntry>())
			{
				if (entry?.slug == null || !InoteSlug.IsMatch(entry.slug) || !seen.Add(entry.slug)) continue;
				string title = First(entry.title);
				if (title == null) continue;
				string artist = First(entry.artist) ?? "";
				var difficulties = InoteDifficulties(entry);
				// specs.json mixes both key shapes: older charts use the numeric slug, newer ones
				// the full entry id (for example "100017-future"). Looking up only the slug left half
				// of the shop browser-only, so try the id as well before falling back.
				specs.TryGetValue(entry.slug, out var spec);
				if (spec == null && !string.IsNullOrEmpty(entry.id))
					specs.TryGetValue(entry.id, out spec);
				string maidata = spec == null ? null : FileUrl(spec, "maidata.txt");
				string track = spec == null ? null : FileUrl(spec, "track.mp3");
				if (maidata == null || track == null)
				{
					// No verified file pair: keep the browser flow for this chart.
					songs.Add(OnlineCatalog.Entry.Browser(title, artist, Inote + "/" + entry.slug, difficulties).WithCover(entry.media?.cover_url));
					continue;
				}
				songs.Add(OnlineCatalog.Entry.Catalog("inote:" + entry.slug, title, artist, Inote + "/" + entry.slug,
					OnlineCatalog.DownloadPlan.MaidataTrack, maidata + "|" + track, difficulties).WithCover(entry.media?.cover_url));
			}
			return songs;
		}

		/// <summary>
		///     The design's own difficulty table, in slot order. It ships in the catalog payload, so
		///     showing it costs no extra request; charts without one keep an empty list as before.
		///     Rows with a level but no name use the shared slot table (Easy=1 … Re:Master=6, as in
		///     maidata's &amp;lv_N keys), and a designer-only slot without a level counts as one:
		///     it is a real chart, it just has no rating yet. A slot appearing twice keeps its first
		///     row, so the list never shows two "Master 13+" chips for one chart.
		/// </summary>
		static OnlineCatalog.Difficulty[] InoteDifficulties(InoteEntry entry)
		{
			var table = entry?.difficulties;
			if (table == null)
				return Array.Empty<OnlineCatalog.Difficulty>();
			var rows = new List<(int Slot, OnlineCatalog.Difficulty Info)>(table.Length);
			var seen = new HashSet<(int Slot, string Name)>();
			foreach (var part in table)
			{
				if (part == null)
					continue;
				string level = string.IsNullOrWhiteSpace(part.level) ? null : part.level.Trim();
				if (level == null && string.IsNullOrWhiteSpace(part.name) && string.IsNullOrWhiteSpace(part.designer))
					continue;
				string name = string.IsNullOrWhiteSpace(part.name)
					? OnlineCatalog.SlotName(part.slot)
					: part.name.Trim();
				// One chart, one chip: the same chart repeated across slots (the one Utage entry
				// ships the identical row on slots 2 and 3) collapses by name, not by slot, while a
				// true repeat of a slot keeps its first row - "Master 13+" beats "Master 99".
				// Utage is a party slot, not a rating: it lives after Re:Master in slot 7.
				int slot = name == "Utage" ? 7 : part.slot;
				if (!seen.Add((slot, name)))
					continue;
				rows.Add((slot, new OnlineCatalog.Difficulty(name, level ?? "-")));
			}
			rows.Sort((left, right) => left.Slot.CompareTo(right.Slot));
			var result = new OnlineCatalog.Difficulty[rows.Count];
			for (int i = 0; i < rows.Count; i++)
				result[i] = rows[i].Info;
			return result;
		}
		/// <summary>Resolves one INOTE spec file: absolute for the CDN, site-relative for maidata.</summary>
		static string FileUrl(InoteSpec spec, string name)
		{
			foreach (var file in spec.files ?? Array.Empty<InoteSpecFile>())
				if (file?.name == name && !string.IsNullOrEmpty(file.url))
					return file.url.StartsWith("http", StringComparison.Ordinal)
						? file.url : InoteHost + file.url;
			return null;
		}

		static IReadOnlyList<OnlineCatalog.Entry> BindTalo(TaloFeed feed)
		{
			var songs = new List<OnlineCatalog.Entry>();
			var seen = new HashSet<string>(StringComparer.Ordinal);
			foreach (var song in feed?.songs ?? Array.Empty<TaloSong>())
			{
				// Orphan entries are index rows without a chart file on the repo; they 404.
				if (song == null || song._isOrphan || string.IsNullOrWhiteSpace(song.title)) continue;
				string file = string.IsNullOrWhiteSpace(song._chartFile) ? song.title.Trim() : song._chartFile;
				if (!seen.Add(file)) continue;
				string artist = (song.type + " " + song.basic_info?.artist).Trim();
				songs.Add(OnlineCatalog.Entry.Catalog("talobot:" + Sanitize(file),
					song.title.Trim(), artist, Talo + "?q=" + Uri.EscapeDataString(file),
					OnlineCatalog.DownloadPlan.Archive,
					TaloCharts + Uri.EscapeDataString(Sanitize(file) + ".adx") + "?download=true", TaloLevels(song.level))
					.WithCover(Talo + "covers/" + Uri.EscapeDataString(Sanitize(file) + ".webp")));
			}
			return songs;
		}

		static OnlineCatalog.Difficulty[] TaloLevels(string[] levels)
		{
			var result = new List<OnlineCatalog.Difficulty>();
			for (int i = 0; levels != null && i < levels.Length && i < 7; i++)
				if (!string.IsNullOrWhiteSpace(levels[i]))
					result.Add(new OnlineCatalog.Difficulty(OnlineCatalog.SlotName(i + 2), levels[i].Trim()));
			return result.ToArray();
		}

		static IReadOnlyList<OnlineCatalog.Entry> BindWmcPayload(string json)
		{
			var entries = new List<WmcEntry>();
			foreach (string item in EnumerateObjects(json))
			{
				var entry = JsonUtility.FromJson<WmcEntry>(item);
				if (entry == null) continue;
				var levels = new List<OnlineCatalog.Difficulty>();
				foreach (Match match in WmcLevel.Matches(item))
				{
					int slot = match.Groups[1].Value[0] - '0';
					levels.Add(new OnlineCatalog.Difficulty(OnlineCatalog.SlotName(slot), match.Groups[2].Value));
				}
				entry.ParsedLevels = levels.ToArray();
				entries.Add(entry);
			}
			return BindWmc(new WmcFeed { entries = entries.ToArray() });
		}

		static readonly Regex WmcLevel = new("\"([1-7])\"\\s*:\\s*\\{\\s*\"raw\"\\s*:\\s*\"([0-9+?. |]+)\"", RegexOptions.CultureInvariant, ParseTimeout);

		static IReadOnlyList<OnlineCatalog.Entry> BindWmc(WmcFeed feed)
		{
			var songs = new List<OnlineCatalog.Entry>();
			var seen = new HashSet<string>(StringComparer.Ordinal);
			foreach (var entry in feed?.entries ?? Array.Empty<WmcEntry>())
			{
				string title = First(entry?.displayName) ?? First(entry?.title);
				if (entry?.shortid == null || !WmcId.IsMatch(entry.shortid) || title == null ||
				    !seen.Add(entry.shortid)) continue;
				// The shop builds single-song archives on request; the URL shape comes from the site's own
				// download buttons (/api/download/{versionFolder}/{folderName}/{format}). versionFolder and
				// folderName arrive on the song list entries themselves.
				string folder = Uri.EscapeDataString(First(entry.versionFolder) ?? "");
				string name = Uri.EscapeDataString(First(entry.folderName) ?? "");
				string download = folder.Length > 0 && name.Length > 0
					? WmcApi + "api/download/" + folder + "/" + name + "/adx"
					: null;
				var item = download == null
					? OnlineCatalog.Entry.Browser(title, First(entry.artist) ?? "", Wmc + "song/" + entry.shortid, entry.ParsedLevels)
					: OnlineCatalog.Entry.Catalog("awmc:" + entry.shortid, title, First(entry.artist) ?? "",
						Wmc + "song/" + entry.shortid, OnlineCatalog.DownloadPlan.ShopArchive, download, entry.ParsedLevels);
				if (entry.image == "bg.jpg" || entry.image == "bg.png")
					item.WithCover(WmcApi + "s/" + entry.shortid + "/" + entry.image);
				songs.Add(item);
			}
			return songs;
		}

		// ---------------------------------------------------------------- majdata.net
		//
		// The Majdata.Net tab, backed by the site's own catalogue API instead of the curated
		// recommendation list: 20,500 charts, 30 per page, searched server-side. Chart and track
		// downloads keep using MajdataOnlineDownload, which talks to the same origin.

		const string MajdataListUrl = "https://majdata.net/api3/api/maichart/list?sort=";

		[Serializable]
		sealed class MajdataChart
		{
			public string id;
			public string title;
			public string artist;
			public string designer;
			public string[] levels;
		}

		// The site reports seven level slots per chart; indexes 1..5 are the playable
		// difficulties and 0 / 6 are reserved, always empty on the payloads seen so far.
		static readonly string[] MajdataLevelNames =
			{ string.Empty, "Basic", "Advanced", "Expert", "Master", "Re:Master", string.Empty };

		/// <summary>
		///     One page of the Majdata.Net chart directory (the site fixes the page size; the last page
		///     may be shorter or empty). The site searches server-side, so a query travels as its search
		///     parameter and the paging starts over from page zero. <paramref name="sort"/> is the site's
		///     own ordering token and travels escaped: empty keeps its newest-first default, while
		///     "topp", "commp" and "playp" order by score, comments and downloads.
		/// </summary>
		internal static OnlineCatalog.Entry[] LoadMajdata(int page, string search, string sort = "") =>
			ParseMajdata(Fetch(MajdataUrl(page, search, sort)));

		/// <summary>The request URL behind <see cref="LoadMajdata"/>; split out so tests can pin the escaping.</summary>
		internal static string MajdataUrl(int page, string search, string sort) =>
			MajdataListUrl + Uri.EscapeDataString(sort ?? "") +
			(string.IsNullOrWhiteSpace(search) ? "" : "&search=" + Uri.EscapeDataString(search.Trim())) +
			"&page=" + Mathf.Max(0, page);

		/// <summary>Splits the directory payload into entries; the network-free half, for tests.</summary>
		internal static OnlineCatalog.Entry[] ParseMajdata(string json)
		{
			var entries = new List<OnlineCatalog.Entry>();
			foreach (string item in EnumerateObjects(json))
			{
				MajdataChart chart;
				try { chart = JsonUtility.FromJson<MajdataChart>(item); }
				catch (ArgumentException) { continue; }
				if (chart == null || string.IsNullOrWhiteSpace(chart.id) || string.IsNullOrWhiteSpace(chart.title))
					continue;
				if (!Guid.TryParse(chart.id, out Guid id))
					continue;
				entries.Add(new OnlineCatalog.Entry(id.ToString("D"), chart.title.Trim(),
					(string.IsNullOrWhiteSpace(chart.artist) ? chart.designer : chart.artist)?.Trim(),
					MajdataLevels(chart.levels)));
			}
			return entries.ToArray();
		}

		static OnlineCatalog.Difficulty[] MajdataLevels(string[] levels)
		{
			if (levels == null)
				return Array.Empty<OnlineCatalog.Difficulty>();
			var result = new List<OnlineCatalog.Difficulty>(levels.Length);
			for (int i = 0; i < levels.Length && i < MajdataLevelNames.Length; i++)
			{
				if (string.IsNullOrWhiteSpace(levels[i]) || string.IsNullOrWhiteSpace(MajdataLevelNames[i]))
					continue;
				result.Add(new OnlineCatalog.Difficulty(MajdataLevelNames[i], levels[i].Trim()));
			}
			return result.ToArray();
		}

		/// <summary>
		///     Yields each top-level object literal of a JSON array so JsonUtility can read one chart at
		///     a time - it cannot parse a bare array.
		/// </summary>
		static IEnumerable<string> EnumerateObjects(string json)
		{
			if (json == null)
				yield break;
			int depth = 0;
			int start = -1;
			bool inString = false;
			for (int i = 0; i < json.Length; i++)
			{
				char c = json[i];
				if (inString)
				{
					if (c == '\\') i++;
					else if (c == Quote) inString = false;
					continue;
				}
				if (c == Quote) { inString = true; continue; }
				if (c == '{')
				{
					if (depth == 0) start = i;
					depth++;
				}
				else if (c == '}')
				{
					depth--;
					if (depth == 0 && start >= 0)
					{
						yield return json.Substring(start, i - start + 1);
						start = -1;
					}
				}
			}
		}

		static IReadOnlyList<OnlineCatalog.Entry> RequireSongs(IReadOnlyList<OnlineCatalog.Entry> songs) =>
			songs.Count > 0 ? songs : throw new InvalidDataException("No charts found in the source catalog.");
	}
}
