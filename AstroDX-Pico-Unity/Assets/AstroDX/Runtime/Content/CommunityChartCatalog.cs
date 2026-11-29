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
	internal static class CommunityChartCatalog
	{
		internal const string Inote = "https://adxdls.saop.cc/en/charts";
		internal const string Wmc = "https://download.wmc.pub/en/";
		const int Limit = 8 * 1024 * 1024;
		static readonly TimeSpan ParseTimeout = TimeSpan.FromSeconds(2);
		static readonly Regex Cards = new(@"<a\b[^>]*\bdata-chart-card=""true""[^>]*\bhref=""/en/charts/([0-9]{1,12})""[^>]*>(.*?)</a>",
			RegexOptions.Singleline | RegexOptions.CultureInvariant, ParseTimeout);
		static readonly Regex Title = new(@"<h3\b[^>]*>(.*?)</h3>", RegexOptions.Singleline, ParseTimeout);
		static readonly Regex Artist = new(@"<p\b[^>]*>(.*?)</p>", RegexOptions.Singleline, ParseTimeout);
		static readonly Regex Tags = new(@"<[^>]+>", RegexOptions.None, ParseTimeout);
		static readonly Regex Feed = new(@"https://when\.axql\.love/data/songs/[0-9a-f]{8,64}\.v2\.json(?="")",
			RegexOptions.CultureInvariant, ParseTimeout);
		static readonly Regex WmcId = new(@"\A[0-9]{1,12}\z", RegexOptions.CultureInvariant, ParseTimeout);

		[Serializable]
		sealed class WmcFeed { public WmcSong[] songs; }
		[Serializable]
		sealed class WmcSong { public string title, displayName, artist, shortid; }

		internal const string Talo = "https://adx.talobot.top/";

		[Serializable] sealed class TaloFeed { public TaloSong[] songs; }
		[Serializable] sealed class TaloSong { public string title, type, _chartFile; public TaloInfo basic_info; }
		[Serializable] sealed class TaloInfo { public string artist; }

		internal static IReadOnlyList<OnlineCatalog.Entry> LoadTalo()
		{
			string json = Fetch(Talo + "data/music_data_extended.json");
			var feed = JsonUtility.FromJson<TaloFeed>("{\"songs\":" + json + "}");
			var rows = new List<OnlineCatalog.Entry>();
			foreach (var song in feed?.songs ?? Array.Empty<TaloSong>())
			{
				if (song == null || string.IsNullOrWhiteSpace(song.title)) continue;
				string query = string.IsNullOrWhiteSpace(song._chartFile) ? song.title : song._chartFile;
				rows.Add(new OnlineCatalog.Entry(song.title, (song.type + " " + song.basic_info?.artist).Trim(),
					Talo + "?q=" + Uri.EscapeDataString(query)));
			}
			return RequireSongs(rows);
		}

		internal static IReadOnlyList<OnlineCatalog.Entry> Load(bool inote)
		{
			if (inote)
				return ParseInote(Fetch(Inote));
			string url = FindWmcFeed(Fetch(Wmc));
			return ParseWmc(Fetch(url));
		}

		internal static IReadOnlyList<OnlineCatalog.Entry> ParseInote(string html)
		{
			var songs = new List<OnlineCatalog.Entry>();
			var seen = new HashSet<string>(StringComparer.Ordinal);
			foreach (Match card in Cards.Matches(html))
			{
				string id = card.Groups[1].Value;
				string title = ReadTag(Title, card.Groups[2].Value);
				if (title.Length != 0 && seen.Add(id))
					songs.Add(new OnlineCatalog.Entry(title, ReadTag(Artist, card.Groups[2].Value), Inote + "/" + id));
			}
			return RequireSongs(songs);
		}

		static string ReadTag(Regex pattern, string html)
		{
			Match match = pattern.Match(html);
			return match.Success ? WebUtility.HtmlDecode(Tags.Replace(match.Groups[1].Value, "")).Trim() : "";
		}

		internal static string FindWmcFeed(string html)
		{
			Match match = Feed.Match(html);
			if (!match.Success)
				throw new InvalidDataException("AWMC catalog feed not found.");
			return match.Value;
		}

		internal static IReadOnlyList<OnlineCatalog.Entry> ParseWmc(string json)
		{
			var songs = new List<OnlineCatalog.Entry>();
			var seen = new HashSet<string>(StringComparer.Ordinal);
			var feed = JsonUtility.FromJson<WmcFeed>("{\"songs\":" + json + "}");
			foreach (var item in feed?.songs ?? Array.Empty<WmcSong>())
			{
				if (item == null || item.shortid == null || !WmcId.IsMatch(item.shortid)) continue;
				string title = string.IsNullOrWhiteSpace(item.displayName) ? item.title : item.displayName;
				if (!string.IsNullOrWhiteSpace(title) && seen.Add(item.shortid))
					songs.Add(new OnlineCatalog.Entry(title.Trim(), item.artist ?? "", Wmc + "song/" + item.shortid));
			}
			return RequireSongs(songs);
		}

		static IReadOnlyList<OnlineCatalog.Entry> RequireSongs(List<OnlineCatalog.Entry> songs) =>
			songs.Count > 0 ? songs : throw new InvalidDataException("No charts found in the source catalog.");

		static string Fetch(string url)
		{
			var request = (HttpWebRequest)WebRequest.Create(url);
			request.AllowAutoRedirect = false;
			request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
			request.Timeout = request.ReadWriteTimeout = 10000;
			request.UserAgent = "AstroDX-OnlineImport/1.0";
			using var timeout = new CancellationTokenSource(18000);
			using var abort = timeout.Token.Register(request.Abort);
			using var response = (HttpWebResponse)request.GetResponse();
			if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > Limit)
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
			timeout.Token.ThrowIfCancellationRequested();
			return Encoding.UTF8.GetString(body.ToArray());
		}
	}
}
