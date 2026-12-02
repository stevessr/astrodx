using System;
using System.Collections.Generic;
using AstroDX.Runtime.Content;
using NUnit.Framework;

namespace AstroDX.Tests
{
	/// <summary>
	///     Difficulty metadata regressions for the online shop catalogs. The INOTE flight-chunk
	///     payload below is a real chunk from adxdls.saop.cc, trimmed to the difficulty shapes that
	///     matter: its own difficulty table must reach both <see cref="OnlineCatalog.Entry"/>
	///     factories in slot order without inventing or duplicating rows, and the level/band
	///     helpers behind the browse sort and filters must weigh levels exactly as the menu expects.
	/// </summary>
	public sealed class CatalogMetadataRegressionTests
	{
		[Test]
		public void Mai2CatalogUsesVerifiedOneCatHostAndNativeAdx()
		{
			var items = CommunityChartCatalog.ParseMai2(@"{
				""success"":true,""data"":[{""id"":""10"",""title"":""Song"",""level"":[""5"",""7+""]},
					{""id"":""../bad"",""title"":""Invalid""}]}");
			Assert.That(items.Count, Is.EqualTo(1));
			Assert.That(items[0].Key, Is.EqualTo("mai2:10"));
			Assert.That(items[0].Difficulties[1].Level, Is.EqualTo("7+"));
			Assert.That(items[0].DownloadUrl, Is.EqualTo("https://dw.moant.cn:34225/api/downloadMusic?musicId=10&adx=1"));
			Assert.That(CommunityChartCatalog.IsMai2Origin(new Uri(items[0].CoverUrl)), Is.True);
			Assert.That(CommunityChartCatalog.IsMai2Origin(new Uri("https://dw.moant.cn/api")), Is.False);
		}

		[Test]
		public void WmcAndTaloSupplyDifficultyMetadata()
		{
			var awmc = CommunityChartCatalog.ParseWmc(@"[{""shortid"":""011630"",""title"":""Song"",""levels"":{""2"":{""raw"":""3.0"",""num"":3},""5"":{""raw"":""13+"",""num"":13.6}}}]")[0];
			Assert.That(awmc.Difficulties.Count, Is.EqualTo(2));
			Assert.That(awmc.Difficulties[1].Name, Is.EqualTo("Master"));
			Assert.That(awmc.Difficulties[1].Level, Is.EqualTo("13+"));
			var talo = CommunityChartCatalog.ParseTalo(@"[{""title"":""Song"",""level"":[""5"",""7"",""9"",""12+""]}]")[0];
			Assert.That(talo.Difficulties.Count, Is.EqualTo(4));
			Assert.That(talo.Difficulties[3].Level, Is.EqualTo("12+"));
		}

		[Test]
		public void CatalogsExposeProviderCoverLinks()
		{
			const string id = "f82d5be9-8055-4a7c-a461-efe6cf07925d";
			var majdata = CommunityChartCatalog.ParseMajdata("[{\"id\":\"" + id + "\",\"title\":\"Track\"}]");
			Assert.That(majdata[0].CoverUrl, Is.EqualTo("https://majdata.net/api3/api/maichart/" + id + "/image"));
			var wmc = CommunityChartCatalog.ParseWmc("[{\"shortid\":\"011630\",\"title\":\"Track\",\"image\":\"bg.png\"}]");
			Assert.That(wmc[0].CoverUrl, Is.EqualTo("https://download.wmc.pub/s/011630/bg.png"));
			var talo = CommunityChartCatalog.ParseTalo("[{\"title\":\"True Love Song\",\"_chartFile\":\"True Love Song\"}]");
			Assert.That(talo[0].CoverUrl, Is.EqualTo("https://adx.talobot.top/covers/True%20Love%20Song.webp"));
			Assert.That(new OnlineCatalog.Entry("Track", "Artist", "").WithCover("file:///local/cover.png").CoverUrl, Is.Null);
		}

		[Test]
		public void InoteDifficultyTableReachesBrowserAndNativeEntriesInSlotOrder()
		{
			string page = FlightChunk("2d:", InoteCatalogBody());
			var noSpecs = new Dictionary<string, CommunityChartCatalog.InoteSpec>();

			var browser = CommunityChartCatalog.ParseInotePage(page, noSpecs);

			// The standard shape: four rated rows, already in slot order on the wire.
			var loveJoy = For(browser, "10");
			Assert.That(loveJoy.Plan, Is.EqualTo(OnlineCatalog.DownloadPlan.None),
				"without specs.json the chart stays browser-only");
			Assert.That(loveJoy.Difficulties.Count, Is.EqualTo(4));
			Assert.That(loveJoy.Difficulties[0].Name, Is.EqualTo("Basic"));
			Assert.That(loveJoy.Difficulties[0].Level, Is.EqualTo("5.0"));
			Assert.That(loveJoy.Difficulties[1].Name, Is.EqualTo("Advanced"));
			Assert.That(loveJoy.Difficulties[1].Level, Is.EqualTo("7.1"));
			Assert.That(loveJoy.Difficulties[2].Name, Is.EqualTo("Expert"));
			Assert.That(loveJoy.Difficulties[3].Name, Is.EqualTo("Master"));
			Assert.That(loveJoy.Difficulties[3].Level, Is.EqualTo("9.9"));

			// Rows arrive out of order here: the binder sorts them by slot and keeps the first row
			// of a repeated slot, so the shop cannot show "Master 99" next to "Master 13+".
			var xodus = For(browser, "12061");
			Assert.That(xodus.Difficulties.Count, Is.EqualTo(5));
			Assert.That(xodus.Difficulties[0].Name, Is.EqualTo("Basic"));
			Assert.That(xodus.Difficulties[0].Level, Is.EqualTo("5.0"));
			Assert.That(xodus.Difficulties[1].Name, Is.EqualTo("Advanced"),
				"an empty name falls back to the shared slot table");
			Assert.That(xodus.Difficulties[1].Level, Is.EqualTo("7.2"));
			Assert.That(xodus.Difficulties[2].Name, Is.EqualTo("Expert"));
			Assert.That(xodus.Difficulties[2].Level, Is.EqualTo("10.8"));
			Assert.That(xodus.Difficulties[3].Name, Is.EqualTo("Master"));
			Assert.That(xodus.Difficulties[3].Level, Is.EqualTo("13+"), "the first row of a slot wins");
			Assert.That(xodus.Difficulties[4].Name, Is.EqualTo("Original"), "slot 7 is the Original slot");
			Assert.That(xodus.Difficulties[4].Level, Is.EqualTo("-"),
				"a designer-only slot is a real chart without a rating");

			// The one Utage chart lists the same row on slots 2 and 3; the duplicate must not
			// produce a second chip.
			var utage = For(browser, "110816");
			Assert.That(utage.Difficulties.Count, Is.EqualTo(1));
			Assert.That(utage.Difficulties[0].Name, Is.EqualTo("Utage"));
			Assert.That(utage.Difficulties[0].Level, Is.EqualTo("13?"));

			// A designer-only slot without a level still counts as a chart; an absent or empty
			// table does not.
			var aircity = For(browser, "6");
			Assert.That(aircity.Difficulties.Count, Is.EqualTo(3));
			Assert.That(aircity.Difficulties[1].Name, Is.EqualTo("Advanced"));
			Assert.That(aircity.Difficulties[1].Level, Is.EqualTo("-"));
			Assert.That(For(browser, "8").Difficulties.Count, Is.EqualTo(0), "an empty table has no charts");
			Assert.That(For(browser, "9").Difficulties.Count, Is.EqualTo(0), "a missing table has no charts");

			// The same table rides along when the chart gets a native download plan.
			var specs = new Dictionary<string, CommunityChartCatalog.InoteSpec>
			{
				["10-love-joy"] = new()
				{
					files = new[]
					{
						new CommunityChartCatalog.InoteSpecFile { name = "maidata.txt", url = "/adxcs/10-love-joy/maidata.txt" },
						new CommunityChartCatalog.InoteSpecFile { name = "track.mp3", url = "https://astrodx-charts.saop.cc/0/10-love-joy/track.mp3" }
					}
				},
				["12061"] = new()
				{
					files = new[]
					{
						new CommunityChartCatalog.InoteSpecFile { name = "maidata.txt", url = "/adxcs/12061/maidata.txt" },
						new CommunityChartCatalog.InoteSpecFile { name = "track.mp3", url = "https://astrodx-charts.saop.cc/1/12061/track.mp3" }
					}
				}
			};
			var native = CommunityChartCatalog.ParseInotePage(page, specs);
			var nativeLoveJoy = For(native, "10");
			Assert.That(nativeLoveJoy.Plan, Is.EqualTo(OnlineCatalog.DownloadPlan.MaidataTrack));
			Assert.That(nativeLoveJoy.Key, Is.EqualTo("inote:10"));
			Assert.That(nativeLoveJoy.DownloadUrl, Is.EqualTo(
				"https://adxdls.saop.cc/adxcs/10-love-joy/maidata.txt|https://astrodx-charts.saop.cc/0/10-love-joy/track.mp3"));
			Assert.That(nativeLoveJoy.Difficulties.Count, Is.EqualTo(loveJoy.Difficulties.Count),
				"the browser and native factories carry the same table");
			for (int i = 0; i < loveJoy.Difficulties.Count; i++)
			{
				Assert.That(nativeLoveJoy.Difficulties[i].Name, Is.EqualTo(loveJoy.Difficulties[i].Name));
				Assert.That(nativeLoveJoy.Difficulties[i].Level, Is.EqualTo(loveJoy.Difficulties[i].Level));
			}
			var nativeXodus = For(native, "12061");
			Assert.That(nativeXodus.Key, Is.EqualTo("inote:12061"));
			Assert.That(nativeXodus.Difficulties.Count, Is.EqualTo(xodus.Difficulties.Count));
			Assert.That(nativeXodus.Difficulties[4].Name, Is.EqualTo("Original"));
		}

		[Test]
		[SetCulture("fr-FR")]
		public void LevelValueWeighsLevelsTheSameOnEveryLocale()
		{
			Assert.That(OnlineCatalog.LevelValue("13"), Is.EqualTo(13.0).Within(1e-9));
			Assert.That(OnlineCatalog.LevelValue("13+"), Is.EqualTo(13.6).Within(1e-9),
				"a plus outranks every plain decimal of its integer");
			Assert.That(OnlineCatalog.LevelValue("13.6"), Is.EqualTo(13.6).Within(1e-9));
			Assert.That(OnlineCatalog.LevelValue("13.7"), Is.EqualTo(13.7).Within(1e-9),
				"a plus never demotes a higher decimal");
			Assert.That(OnlineCatalog.LevelValue("13?"), Is.EqualTo(13.2).Within(1e-9));
			Assert.That(OnlineCatalog.LevelValue("13+?"), Is.EqualTo(13.6).Within(1e-9),
				"only one trailing marker counts and a plus outranks a question mark");
			Assert.That(OnlineCatalog.LevelValue("14+?"), Is.EqualTo(14.6).Within(1e-9));
			Assert.That(OnlineCatalog.LevelValue("6+"), Is.EqualTo(6.6).Within(1e-9));
			Assert.That(OnlineCatalog.LevelValue("15?"), Is.EqualTo(15.2).Within(1e-9));
			Assert.That(OnlineCatalog.LevelValue("5.0"), Is.EqualTo(5.0).Within(1e-9),
				"the decimal point is locale-invariant");
			Assert.That(OnlineCatalog.LevelValue("+3"), Is.EqualTo(3.0).Within(1e-9));
			Assert.That(OnlineCatalog.LevelValue(".5"), Is.EqualTo(0.5).Within(1e-9));
			Assert.That(OnlineCatalog.LevelValue("1e+3"), Is.EqualTo(1000.0).Within(1e-9),
				"a sign inside the number is not a marker");
			Assert.That(OnlineCatalog.LevelValue("13 +"), Is.EqualTo(13.6).Within(1e-9));

			// Anything without a finite non-negative base number is unknown, never a rating.
			foreach (string level in new[]
			{
				"", "   ", "abc", "-", "5,5", "-2", "NaN", "Infinity", "-Infinity", "1e309", "+"
			})
				Assert.That(OnlineCatalog.LevelValue(level), Is.EqualTo(0.0),
					"'" + level + "' has no usable rating");
		}

		[Test]
		public void LevelBandsFollowTheSlotEdgesAndNeverClaimUnknownRatings()
		{
			for (int band = 1; band <= OnlineCatalog.MaxLevelBand; band++)
				Assert.That(OnlineCatalog.InLevelBand(0.0, band), Is.False,
					"a chart without a rating matches no band");

			Assert.That(OnlineCatalog.InLevelBand(6.9, 1), Is.True);
			Assert.That(OnlineCatalog.InLevelBand(7.0, 1), Is.False,
				"Easy/Basic stop at 7, as in maidata's slot edges");
			Assert.That(OnlineCatalog.InLevelBand(7.0, 2), Is.True);
			Assert.That(OnlineCatalog.InLevelBand(9.9, 2), Is.True);
			Assert.That(OnlineCatalog.InLevelBand(10.0, 2), Is.False);
			Assert.That(OnlineCatalog.InLevelBand(10.0, 3), Is.True);
			Assert.That(OnlineCatalog.InLevelBand(12.4, 4), Is.True);
			Assert.That(OnlineCatalog.InLevelBand(13.2, 5), Is.True);
			Assert.That(OnlineCatalog.InLevelBand(13.6, 5), Is.True, "13+ belongs to the 13 band");
			Assert.That(OnlineCatalog.InLevelBand(14.0, 6), Is.True);
			Assert.That(OnlineCatalog.InLevelBand(14.5, 6), Is.True, "the plain 14 band runs up to 14.5");
			Assert.That(OnlineCatalog.InLevelBand(14.5, 7), Is.False);
			Assert.That(OnlineCatalog.InLevelBand(14.6, 7), Is.True, "the plus band starts at 14.6");
			Assert.That(OnlineCatalog.InLevelBand(14.6, 6), Is.False);

			// Band 0 is the unfiltered view; an out-of-range band is defensive and shows everything.
			Assert.That(OnlineCatalog.InLevelBand(0.0, 0), Is.True);
			Assert.That(OnlineCatalog.InLevelBand(15.0, OnlineCatalog.MaxLevelBand + 1), Is.True);

			// The INOTE ratings land where the shop's own browser puts them.
			Assert.That(OnlineCatalog.InLevelBand(OnlineCatalog.LevelValue("5.0"), 1), Is.True);
			Assert.That(OnlineCatalog.InLevelBand(OnlineCatalog.LevelValue("7.1"), 2), Is.True);
			Assert.That(OnlineCatalog.InLevelBand(OnlineCatalog.LevelValue("10.5"), 3), Is.True);
			Assert.That(OnlineCatalog.InLevelBand(OnlineCatalog.LevelValue("12.4"), 4), Is.True);
			Assert.That(OnlineCatalog.InLevelBand(OnlineCatalog.LevelValue("13.2"), 5), Is.True);
			Assert.That(OnlineCatalog.InLevelBand(OnlineCatalog.LevelValue("14.6"), 7), Is.True);

			// The display suffixes line up with the band edges end to end.
			Assert.That(OnlineCatalog.InLevelBand(OnlineCatalog.LevelValue("6+"), 1), Is.True);
			Assert.That(OnlineCatalog.InLevelBand(OnlineCatalog.LevelValue("14"), 6), Is.True);
			Assert.That(OnlineCatalog.InLevelBand(OnlineCatalog.LevelValue("14+"), 7), Is.True);
		}

		[Test]
		public void SlotNamesFollowTheMaidataSlotTable()
		{
			Assert.That(OnlineCatalog.SlotName(1), Is.EqualTo("Easy"));
			Assert.That(OnlineCatalog.SlotName(2), Is.EqualTo("Basic"));
			Assert.That(OnlineCatalog.SlotName(3), Is.EqualTo("Advanced"));
			Assert.That(OnlineCatalog.SlotName(4), Is.EqualTo("Expert"));
			Assert.That(OnlineCatalog.SlotName(5), Is.EqualTo("Master"));
			Assert.That(OnlineCatalog.SlotName(6), Is.EqualTo("Re:Master"));
			Assert.That(OnlineCatalog.SlotName(7), Is.EqualTo("Original"));
			Assert.That(OnlineCatalog.SlotName(0), Is.EqualTo("Slot0"), "unknown slots stay readable");
			Assert.That(OnlineCatalog.SlotName(9), Is.EqualTo("Slot9"));
		}

		[Test]
		public void MajdataUrlCarriesTheEscapedSortToken()
		{
			// The live endpoint is list?sort=<token>&page=<n>, with search added only when asked.
			// The browse UI's server-sort choices reach the loader as these tokens.
			Assert.That(CommunityChartCatalog.MajdataUrl(0, "", ""), Is.EqualTo(
				"https://majdata.net/api3/api/maichart/list?sort=&page=0"));
			Assert.That(CommunityChartCatalog.MajdataUrl(2, null, "topp"), Is.EqualTo(
				"https://majdata.net/api3/api/maichart/list?sort=topp&page=2"));
			Assert.That(CommunityChartCatalog.MajdataUrl(-1, "Blue Bird", "commp"), Is.EqualTo(
				"https://majdata.net/api3/api/maichart/list?sort=commp&search=Blue%20Bird&page=0"));
			Assert.That(CommunityChartCatalog.MajdataUrl(1, "", "a&b"), Is.EqualTo(
				"https://majdata.net/api3/api/maichart/list?sort=a%26b&page=1"),
				"a token is escaped, not asked to become a second query parameter");
		}

		[Test]
		public void MajdataLoaderKeepsTheBrowsingSignature()
		{
			// The browse UI injects this three-argument shape, so it must match exactly; the third
			// argument defaults to the newest-first page for direct two-argument callers.
			Func<int, string, string, OnlineCatalog.Entry[]> loader = CommunityChartCatalog.LoadMajdata;
			Assert.That(loader, Is.Not.Null);
			Assert.That(CommunityChartCatalog.MajdataUrl(0, "", ""), Is.EqualTo(
				"https://majdata.net/api3/api/maichart/list?sort=&page=0"),
				"the default sort keeps the shop's newest-first page");
		}

		[Test]
		public void RecommendedCatalogEntriesKeepTheirDifficultyTables()
		{
			var entry = OnlineCatalog.Entries[0];
			Assert.That(entry.Difficulties.Count, Is.EqualTo(4));
			Assert.That(entry.Difficulties[0].Name, Is.EqualTo("Basic"));
			Assert.That(entry.Difficulties[0].Level, Is.EqualTo("4"));
			Assert.That(entry.Difficulties[3].Name, Is.EqualTo("Master"));
			Assert.That(entry.Difficulties[3].Level, Is.EqualTo("13+"));
		}

		static OnlineCatalog.Entry For(IReadOnlyList<OnlineCatalog.Entry> entries, string slug)
		{
			string url = CommunityChartCatalog.Inote + "/" + slug;
			foreach (var entry in entries)
				if (entry.BrowserUrl == url)
					return entry;
			throw new KeyNotFoundException("no INOTE entry for slug " + slug);
		}

		/// <summary>
		///     The catalog body exactly as the INOTE page ships it: a JSON string literal, so every
		///     quote inside it is backslash-escaped and the extractor decodes it before the brace
		///     scan. A real adxdls.saop.cc payload, trimmed to the shapes that matter: the standard
		///     slot order, an out-of-order table with a repeated slot and an empty name, the Utage
		///     chart that lists the same row twice, designer-only slots with and without a level,
		///     and entries whose table is absent or empty.
		/// </summary>
		static string InoteCatalogBody() => "{\"entries\":[{\"id\":\"10-love-joy\",\"slug\":\"10\",\"title\":\"LOVE ＆ JOY\",\"artist\":\"木村由姫 [cover]\",\"category\":\"Remote\",\"subcategory\":\"maimai\",\"version\":\"maimai\",\"versionid\":0,\"genre\":\"POPS＆アニメ\",\"genreid\":101,\"cabinet\":\"SD\",\"short_id\":\"10\",\"bpm\":173,\"added_at\":\"2026-07-15T20:02:17.919003+00:00\",\"assets\":{\"has_audio\":true,\"has_background\":true,\"has_pv\":false,\"has_dx_chart\":false},\"difficulties\":[{\"slot\":2,\"name\":\"Basic\",\"level\":\"5.0\",\"designer\":\"-\"},{\"slot\":3,\"name\":\"Advanced\",\"level\":\"7.1\",\"designer\":\"-\"},{\"slot\":4,\"name\":\"Expert\",\"level\":\"8.1\",\"designer\":\"-\"},{\"slot\":5,\"name\":\"Master\",\"level\":\"9.9\",\"designer\":\"-\"}],\"media\":{\"cover_url\":\"https://astrodx-charts.saop.cc/0/10/bg.png\",\"cover_avif\":\"https://astrodx-charts.saop.cc/0/10/bg.avif\",\"cover_webp\":\"https://astrodx-charts.saop.cc/0/10/bg.webp\"}},{\"id\":\"100-tell-your-world\",\"slug\":\"100\",\"title\":\"Tell Your World\",\"artist\":\"livetune\",\"category\":\"Remote\",\"subcategory\":\"maimai PLUS\",\"version\":\"maimai PLUS\",\"versionid\":1,\"genre\":\"niconico＆ボーカロイド\",\"genreid\":102,\"cabinet\":\"SD\",\"short_id\":\"100\",\"bpm\":150,\"added_at\":\"2026-06-14T20:43:30.373073+00:00\",\"assets\":{\"has_audio\":true,\"has_background\":true,\"has_pv\":true,\"has_dx_chart\":false},\"difficulties\":[{\"slot\":2,\"name\":\"Basic\",\"level\":\"6.0\",\"designer\":\"-\"},{\"slot\":3,\"name\":\"Advanced\",\"level\":\"7.5\",\"designer\":\"-\"},{\"slot\":4,\"name\":\"Expert\",\"level\":\"10.5\",\"designer\":\"譜面-100号とはっぴー\"},{\"slot\":5,\"name\":\"Master\",\"level\":\"12.4\",\"designer\":\"mai-Star\"},{\"slot\":6,\"name\":\"Re:Master\",\"level\":\"13.2\",\"designer\":\"某S氏\"}],\"media\":{\"cover_url\":\"https://astrodx-charts.saop.cc/1/100/bg.png\",\"cover_avif\":\"https://astrodx-charts.saop.cc/1/100/bg.avif\",\"cover_webp\":\"https://astrodx-charts.saop.cc/1/100/bg.webp\"}},{\"id\":\"110816\",\"slug\":\"110816\",\"title\":\"[奏]クレイジークレイジーダンサーズ\",\"artist\":\"帰ってきたヒゲドライバー\",\"category\":\"Remote\",\"subcategory\":\"maimai DX\",\"version\":\"maimai DX\",\"versionid\":11,\"genre\":\"オンゲキ＆ VOCALOID\",\"genreid\":5,\"cabinet\":\"SD\",\"short_id\":\"110816\",\"bpm\":150,\"added_at\":\"2026-06-14T20:43:30.373073+00:00\",\"assets\":{\"has_audio\":true,\"has_background\":true,\"has_pv\":false,\"has_dx_chart\":false},\"difficulties\":[{\"slot\":2,\"name\":\"Utage\",\"level\":\"13?\",\"designer\":\"-\"},{\"slot\":3,\"name\":\"Utage\",\"level\":\"13?\",\"designer\":\"-\"}]},{\"id\":\"12061\",\"slug\":\"12061\",\"title\":\"XODUS\",\"artist\":\"SECRET\",\"category\":\"Remote\",\"subcategory\":\"maimai FiNALE\",\"version\":\"maimai FiNALE\",\"versionid\":10,\"genre\":\"maimai\",\"genreid\":100,\"cabinet\":\"SD\",\"short_id\":\"12061\",\"bpm\":185,\"added_at\":\"2026-06-14T20:43:30.373073+00:00\",\"assets\":{\"has_audio\":true,\"has_background\":true,\"has_pv\":false,\"has_dx_chart\":false},\"difficulties\":[{\"slot\":5,\"name\":\"Master\",\"level\":\"13+\",\"designer\":\"-\"},{\"slot\":2,\"name\":\"Basic\",\"level\":\"5.0\",\"designer\":\"-\"},{\"slot\":4,\"name\":\"Expert\",\"level\":\"10.8\",\"designer\":\"-\"},{\"slot\":5,\"name\":\"Master\",\"level\":\"99\",\"designer\":\"たけちゃん\"},{\"slot\":3,\"name\":\"\",\"level\":\"7.2\",\"designer\":\"-\"},{\"slot\":7,\"name\":\"\",\"level\":\"\",\"designer\":\"fake-md5-hash-of-original-chart\"}]},{\"id\":\"6-ab\",\"slug\":\"6\",\"title\":\"Aircity\",\"artist\":\"Yooh\",\"category\":\"Remote\",\"subcategory\":\"maimai\",\"version\":\"maimai\",\"versionid\":0,\"genre\":\"POPS＆アニメ\",\"genreid\":101,\"cabinet\":\"SD\",\"short_id\":\"6\",\"bpm\":180,\"added_at\":\"2026-07-15T20:02:17.919003+00:00\",\"assets\":{\"has_audio\":true,\"has_background\":true,\"has_pv\":false,\"has_dx_chart\":false},\"difficulties\":[{\"slot\":2,\"name\":\"Basic\",\"level\":\"4.0\",\"designer\":\"-\"},{\"slot\":3,\"name\":\"\",\"level\":\"\",\"designer\":\"charter-advanced\"},{\"slot\":5,\"name\":\"Master\",\"level\":\"12.0\",\"designer\":\"-\"}]},{\"id\":\"8-empty\",\"slug\":\"8\",\"title\":\"Empty Table\",\"artist\":\"who\",\"difficulties\":[]},{\"id\":\"9-blank\",\"slug\":\"9\",\"title\":\"No Table\",\"artist\":\"who\"}]}";

		/// <summary>Wraps a body in the escaped flight-chunk string literal the page emits.</summary>
		static string FlightChunk(string label, string body)
		{
			const char Esc = (char)92, Q = (char)34;
			// Same shape as the page: push([1,"2d:[\"<escaped body>\"]")
			return "<script>self.__next_f.push([1," + Q + label + "[" +
				body.Replace(Q.ToString(), Esc.ToString() + Q) + "]" + Q + "])" + "</script>";
		}
	}
}
