using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Runtime.Presentation
{
	public enum UiText
	{
		ArcadeGuide, LayoutGuide,
		PausePlacement,
		PausePlacementHint,
		PausePresets,
		PauseReset,
		Songs,
		Skins,
		Settings,
		SongSelect,
		Previous,
		Next,
		Back,
		BackToSongs,
		BackToLibrary,
		OnlineImport,
		ImportFiles,
		ImportRefresh,
		Rescan,
		SelectSong,
		NoSongs,
		Difficulty,
		Difficulties,
		Start,
		SelectedChart,
		EmptyLibrary,
		LibraryCounts,
		Untitled,
		ChartName,
		ChartAuthor,
		MissingDifficulties,
		DifficultyLevel,
		NoSongDifficulties,
		Easy,
		Basic,
		Advanced,
		Expert,
		Master,
		ReMaster,
		OriginalSkin,
		PlaySettings,
		CabinetSettings,
		Language,
		TimingOffset,
		NoteSpeed,
		TouchSpeed,
		MusicVolume,
		HitSound,
		ButtonSound,
		ScreenDim,
		Graphics,
		RenderScale,
		Msaa,
		Foveation,
		CabinetTheme,
		MirrorRight,
		CabinetLight,
		BoardRadius,
		BoardDistance,
		BoardHeight,
		Controller,
		Haptics,
		CenterHud,
		TurnMode,
		MenuSensitivity,
		WideWindow,
		WideWindowHint,
		WideWindowOff,
		WideWindowBadge,
		DeveloperTools,
		Background,
		BackgroundDefault,
		BackgroundCustom,
		BackgroundImage,
		BackgroundBuiltIn,
		BackgroundFolder,
		BackgroundHint,
		BackgroundApplied,
		BackgroundBlocked,
		BackgroundPassthroughOff,
		Recenter,
		Off,
		On,
		Auto,
		Physical,
		RaySweep,
		Trigger,
		SnapTurn,
		SmoothTurn,
		Low,
		Medium,
		Med,
		High,
		Ultra,
		Custom,
		TopHigh,
		Pause,
		Paused,
		Resume,
		Retry,
		Results,
		Achievement,
		AllPerfectPlus,
		AllPerfect,
		FullComboPlus,
		FullCombo,
		Clear,
		Failed,
		Judgements,
		Timing,
		MaxCombo,
		Loading,
		LoadingChart,
		LoadingAudio,
		RecommendedCharts,
		DownloadImport,
		CatalogDownloaded,
		MajdataCatalog,
		ChartTransfer,
		AudioTransfer,
		CheckingChart,
		ExternalImportHint,
		OpenChartPage,
		MoreSources,
		SourceLoading,
		SourceFailed,
		SearchCharts,
		Search,
		NoteMotion,
		MotionOfficial,
		MotionSubtle,
		MotionFlat,
		DisplayMode,
		DisplayPanel,
		DisplayScreen,
		QuickNav,
		ReducedEffects,
		SearchClear,
		NewRecord,
		FirstRecord,
		PreviousBest,
		SnapSearching,
		SnapFoundWall,
		SnapFoundFloor,
		SnapFoundCeiling,
		SnapNotFound,
		ImportInProgress,
		DownloadingAndImporting,
		Scanning,
		ImportingInbox,
		Rescanning,
		MissingSongAudio,
		ChartHasNoNotes,
		ChartParseFailed,
		BackCheckSongFolder,
		TimingOffsetNextStart,
		InvalidSongLink,
		CatalogQueueFull,
		CatalogWaiting,
		CatalogDownloading,
		CatalogImportFailed,
		OnlineImportError,
		ImportingOnlineCharts,
		UsingOriginalSkin,
		SkinAttribution,
		LibraryWarnings,
		Ready,
		ImportedItems,
		ImportWarnings,
		OnlineImportReady,
		InputNotConfigured,
		InputStatus,
		AudioLoadFailed,
		ScanFailed,
		ImportFailed
	}

	/// <summary>Menu copy for language IDs stored in AstroDXSettings.</summary>
	public static class UiLocalization
	{
		public const int LanguageCount = 3;

		public static int Normalize(int language) => language >= 0 && language < LanguageCount ? language : 0;

		public static string LanguageName(int language) => Normalize(language) switch
		{
			1 => "简体中文",
			2 => "日本語",
			_ => "English"
		};

		public static string Get(int language, UiText key)
		{
			var (english, chinese, japanese) = key switch
			{
				UiText.Songs => ("Songs", "曲库", "楽曲"),
				UiText.Skins => ("Skins", "皮肤", "スキン"),
				UiText.Settings => ("Settings", "设置", "設定"),
				UiText.SongSelect => ("Song select", "选择歌曲", "楽曲選択"),
				UiText.Previous => ("Previous", "上一页", "前へ"),
				UiText.Next => ("Next", "下一页", "次へ"),
				UiText.Back => ("Back", "返回", "戻る"),
				UiText.BackToSongs => ("Back to Songs", "返回曲库", "楽曲一覧へ"),
				UiText.BackToLibrary => ("Back to library", "返回曲库", "楽曲一覧へ"),
				UiText.OnlineImport => ("Online Import", "在线导入", "オンラインインポート"),
				UiText.ImportFiles => ("Import Files", "导入文件", "ファイルをインポート"),
				UiText.ImportRefresh => ("Import & Refresh", "导入并刷新", "インポートして更新"),
				UiText.Rescan => ("Rescan", "重新扫描", "再スキャン"),
				UiText.SelectSong => ("Select a song", "请选择歌曲", "楽曲を選んでください"),
				UiText.NoSongs => ("No songs available", "曲库为空", "楽曲がありません"),
				UiText.Difficulty => ("Difficulty", "难度", "難易度"),
				UiText.Difficulties => ("Difficulties", "难度", "難易度"),
				UiText.Start => ("START", "开始", "スタート"),
				UiText.SelectedChart => ("Selected: {0} {1}", "已选：{0} {1}", "選択中：{0} {1}"),
				UiText.EmptyLibrary => ("Add song folders to {0}/Songs or put .adx/.zip files in Inbox, then import.", "将歌曲文件夹放入 {0}/Songs，或将 .adx/.zip 文件放入 Inbox 后导入。", "楽曲フォルダーを {0}/Songs に入れるか、.adx/.zip を Inbox に入れてインポートしてください。"),
				UiText.LibraryCounts => ("{0} songs · {1} skins", "{0} 首歌曲 · {1} 款皮肤", "楽曲 {0} 曲 · スキン {1} 件"),
				UiText.Untitled => ("Untitled", "未命名", "曲名なし"),
				UiText.ChartName => ("Chart: {0}", "谱面：{0}", "譜面：{0}"),
				UiText.ChartAuthor => ("Chart by {0}", "谱面作者：{0}", "譜面制作：{0}"),
				UiText.MissingDifficulties => ("No difficulties found in maidata.txt", "maidata.txt 中未找到谱面", "maidata.txt に譜面が見つかりません"),
				UiText.DifficultyLevel => ("Level {0}", "等级 {0}", "レベル {0}"),
				UiText.NoSongDifficulties => ("No difficulties in this song.", "这首歌没有谱面。", "この楽曲には譜面がありません。"),
				UiText.Easy => ("EASY", "入门", "かんたん"),
				UiText.Basic => ("BASIC", "基础", "ベーシック"),
				UiText.Advanced => ("ADVANCED", "进阶", "アドバンス"),
				UiText.Expert => ("EXPERT", "专家", "エキスパート"),
				UiText.Master => ("MASTER", "大师", "マスター"),
				UiText.ReMaster => ("Re:MASTER", "Re:大师", "Re:マスター"),
				UiText.OriginalSkin => ("Original (built-in art)", "默认（内置美术）", "オリジナル（内蔵アート）"),
				UiText.PlaySettings => ("Play & display", "游玩与画面", "プレイ・画面"),
				UiText.CabinetSettings => ("Cabinet & input", "机台与输入", "筐体・入力"),
				UiText.LayoutGuide => ("Guide / Edit Ⅱ", "教程 / 编辑暂停键", "ガイド / 配置"),
				UiText.PausePlacement => ("Pause button", "暂停键位置", "一時停止ボタンの位置"),
				UiText.PausePlacementHint => ("Tap the board to place Ⅱ, or drag it. The presets, sliders and − / + buttons fine-tune it.", "在板面上点按放置 Ⅱ，也可直接拖动；预设、滑条与 − / + 可进一步微调。", "ボードをタップして Ⅱ を配置、ドラッグでも移動できます。プリセット・スライダー・− / + で微調整。"),
				UiText.PausePresets => ("Presets", "预设位置", "プリセット"),
				UiText.PauseReset => ("Reset", "复位", "リセット"),
				UiText.ArcadeGuide => ("Set COINS / PLAY in Settings (0 = free) and COINS / TAP for each deposit. Choose a chart, insert credits, then Start.\nOutside play, pinch with both hands or hold both grips. Move together to shift the cabinet, or turn to rotate it.",
					"设置中的 COINS / PLAY 可调整每局币数（0 为免费），COINS / TAP 调整每次投币数量。选曲后点 +N 投币，再点开始。\n非演奏时双手同时捏合，或按住两个手柄的握把键；一起移动可平移机台，水平转动双手可调整朝向。",
					"設定の COINS / PLAY で必要枚数（0 は無料）、COINS / TAP で投入枚数を変更。選曲後 +N で投入して開始。\n演奏外で両手をピンチするか両グリップを握り、両手を動かして筐体を移動・回転。"),
				UiText.Language => ("Language", "语言", "言語"),
				UiText.TimingOffset => ("Timing offset", "判定偏移", "判定調整"),
				UiText.NoteSpeed => ("Note speed", "音符速度", "ノーツ速度"),
				UiText.TouchSpeed => ("Touch speed", "触屏音符速度", "タッチノーツ速度"),
				UiText.MusicVolume => ("Music volume", "音乐音量", "楽曲音量"),
				UiText.HitSound => ("Hit sounds", "判定音", "判定音"),
				UiText.ButtonSound => ("Button volume", "按键音量", "ボタン音量"),
				UiText.ScreenDim => ("Screen dim", "屏幕遮暗", "画面の暗さ"),
				UiText.Graphics => ("Graphics", "画质", "画質"),
				UiText.RenderScale => ("Render scale", "渲染比例", "描画スケール"),
				UiText.Msaa => ("MSAA", "MSAA", "MSAA"),
				UiText.Foveation => ("Foveation", "注视点渲染", "中心窩レンダリング"),
				UiText.CabinetTheme => ("Cabinet theme", "机台主题", "筐体テーマ"),
				UiText.MirrorRight => ("Mirror right cabinet", "镜像右侧机台", "右側筐体をミラー表示"),
				UiText.CabinetLight => ("Cabinet light", "机台灯光", "筐体照明"),
				UiText.BoardRadius => ("Cabinet size", "街机尺寸", "筐体サイズ"),
				UiText.BoardDistance => ("Board distance", "游玩区距离", "プレイエリア距離"),
				UiText.BoardHeight => ("Board height", "游玩区高度", "プレイエリアの高さ"),
				UiText.Controller => ("Controller", "控制器", "コントローラー"),
				UiText.Haptics => ("Haptics", "触觉反馈", "振動フィードバック"),
				UiText.CenterHud => ("Center HUD", "中央计分显示", "中央スコア表示"),
				UiText.TurnMode => ("Turn mode", "转向模式", "回転モード"),
				UiText.MenuSensitivity => ("Menu touch", "菜单灵敏度", "メニュー感度"),
				UiText.WideWindow => ("Wide window", "宽裕模式", "ゆるめ判定"),
				UiText.WideWindowHint => ("Developer aid: widens every judgement window, slide tolerance and touch target. Standard charts are still scored with the shipped windows.", "开发者调试用：放大所有判定窗口、滑动容差与触点范围。正式成绩仍按标准判定计算。", "開発者向け：判定幅・スライド許容・タッチ範囲を広げます。正式スコアは標準判定で計算されます。"),
				UiText.WideWindowOff => ("OFF", "关闭", "オフ"),
				UiText.WideWindowBadge => ("WIDE ×{0}", "宽裕 ×{0}", "ゆるめ ×{0}"),
				UiText.DeveloperTools => ("Developer", "开发者", "開発者"),
				UiText.Background => ("Background", "背景", "背景"),
				UiText.BackgroundDefault => ("Passthrough room (default)", "透视房间（默认）", "パススルー空間（既定）"),
				UiText.BackgroundCustom => ("Custom", "自定义", "カスタム"),
				UiText.BackgroundImage => ("Image", "图片", "画像"),
				UiText.BackgroundBuiltIn => ("Built-in", "内置", "内蔵"),
				UiText.BackgroundFolder => ("Put 360° images (.png/.jpg) in {0} to use them as a background.", "把 360° 图片（.png/.jpg）放进 {0} 即可作为背景。", "360° 画像（.png/.jpg）を {0} に入れると背景に使えます。"),
				UiText.BackgroundHint => ("PICO scenes installed on this headset. Selecting one switches the room behind the cabinet.", "选择头显中已安装的 PICO 场景作为机台背景。", "ヘッドセットに入っている PICO シーンを背景にできます。"),
				UiText.BackgroundApplied => ("Background: {0}", "背景：{0}", "背景：{0}"),
				UiText.BackgroundBlocked => ("Grant the secure-settings permission once, then reopen this page: {0}", "请先用一次 adb 授予权限再打开本页：{0}", "一度だけ adb で権限を付与してから開き直してください：{0}"),
				UiText.BackgroundPassthroughOff => ("Camera passthrough is off for this theme; Passthrough room restores it.", "该主题已关闭摄像头透视；选“透视房间”即可恢复。", "このテーマではカメラのパススルーを無効化しました。「パススルー空間」で戻ります。"),
				UiText.Recenter => ("Recenter board", "重新定位机台", "筐体を再配置"),
				UiText.Off => ("OFF", "关闭", "オフ"),
				UiText.On => ("ON", "开启", "オン"),
				UiText.Auto => ("Auto", "自动", "自動"),
				UiText.Physical => ("Physical", "实体触碰", "直接タッチ"),
				UiText.RaySweep => ("RaySweep", "射线滑动", "レイスイープ"),
				UiText.Trigger => ("Trigger", "扳机", "トリガー"),
				UiText.SnapTurn => ("Snap 30°", "分段 30°", "30°スナップ"),
				UiText.SmoothTurn => ("Smooth", "平滑", "スムーズ"),
				UiText.Low => ("Low", "低", "低"),
				UiText.Medium => ("Medium", "中", "中"),
				UiText.Med => ("Med", "中", "中"),
				UiText.High => ("High", "高", "高"),
				UiText.Ultra => ("Ultra", "极高", "最高"),
				UiText.Custom => ("Custom", "自定义", "カスタム"),
				UiText.TopHigh => ("TopHigh", "最高", "最高"),
				UiText.Pause => ("Pause", "暂停", "一時停止"),
				UiText.Paused => ("Paused", "已暂停", "一時停止中"),
				UiText.Resume => ("Resume", "继续", "再開"),
				UiText.Retry => ("Retry", "重试", "リトライ"),
				UiText.Results => ("Results", "结算", "リザルト"),
				UiText.Achievement => ("Achievement", "达成率", "達成率"),
				UiText.AllPerfectPlus => ("ALL PERFECT+", "全完美+", "オールパーフェクト+"),
				UiText.AllPerfect => ("ALL PERFECT", "全完美", "オールパーフェクト"),
				UiText.FullComboPlus => ("FULL COMBO+", "全连击+", "フルコンボ+"),
				UiText.FullCombo => ("FULL COMBO", "全连击", "フルコンボ"),
				UiText.Clear => ("CLEAR", "通关", "クリア"),
				UiText.Failed => ("FAILED", "未通关", "クリア失敗"),
				UiText.Judgements => ("Critical {0}   Perfect {1}   Great {2}   Good {3}   Miss {4}", "最高判定 {0}   完美 {1}   优秀 {2}   良好 {3}   漏击 {4}", "クリティカル {0}   パーフェクト {1}   グレート {2}   グッド {3}   ミス {4}"),
				UiText.Timing => ("FAST {0}   LATE {1}   ·   Combo {2} / {3}   ·   Notes {4} / {5}", "偏早 {0}   偏晚 {1}   ·   连击 {2} / {3}   ·   音符 {4} / {5}", "早い {0}   遅い {1}   ·   コンボ {2} / {3}   ·   ノーツ {4} / {5}"),
				UiText.MaxCombo => ("max {0}", "最高连击 {0}", "最大コンボ {0}"),
				UiText.Loading => ("Loading…", "加载中…", "読み込み中…"),
				UiText.LoadingChart => ("Loading chart…", "正在加载谱面…", "譜面を読み込み中…"),
				UiText.LoadingAudio => ("Loading audio…", "正在加载音频…", "音声を読み込み中…"),
				UiText.RecommendedCharts => ("Recommended charts", "推荐谱面", "おすすめ譜面"),
				UiText.CatalogDownloaded => ("Downloaded", "已下载", "ダウンロード済み"),
				UiText.MajdataCatalog => ("Majdata.Net · Recommended", "Majdata.Net · 推荐谱面", "Majdata.Net · おすすめ譜面"),
				UiText.ChartTransfer => ("Downloading chart", "正在下载谱面", "譜面をダウンロード中"),
				UiText.AudioTransfer => ("Downloading audio", "正在下载音频", "音声をダウンロード中"),
				UiText.CheckingChart => ("Checking and importing", "正在检查并导入", "確認してインポート中"),
				UiText.OpenChartPage => ("Open download page", "下载页面", "ダウンロードページを開く"),
				UiText.MoreSources => ("More sources", "更多来源", "その他の配信元"),
				UiText.SourceLoading => ("Loading source catalog…", "正在加载谱面…", "譜面リストを読み込み中…"),
				UiText.SourceFailed => ("Catalog unavailable. Select the source again to retry.", "加载失败，请重试。", "読み込み失敗。もう一度選択してください。"),
				UiText.SearchCharts => ("Search charts…", "搜索谱面…", "譜面を検索…"),
				UiText.Search => ("Search", "搜索", "検索"),
				UiText.NoteMotion => ("Note motion", "音符动效", "ノーツモーション"),
				UiText.MotionOfficial => ("Official", "官方", "公式"),
				UiText.MotionSubtle => ("Subtle", "轻微", "控えめ"),
				UiText.MotionFlat => ("Flat", "无", "なし"),
				UiText.DisplayMode => ("Display", "显示方式", "表示方式"),
				UiText.DisplayPanel => ("Panel", "平面", "パネル"),
				UiText.DisplayScreen => ("Screen", "屏幕", "スクリーン"),
				UiText.QuickNav => ("Quick nav", "快捷导航", "クイックナビ"),
				UiText.ReducedEffects => ("Reduced effects", "低动效", "控えめ表示"),
				UiText.SearchClear => ("×", "×", "×"),
				UiText.NewRecord => ("NEW RECORD", "新记录", "新記録"),
				UiText.FirstRecord => ("FIRST CLEAR", "首次通关", "初クリア"),
				UiText.PreviousBest => ("Best {0:F4}%", "最佳 {0:F4}%", "ベスト {0:F4}%"),
				UiText.SnapSearching => ("Looking for a surface…", "正在寻找表面…", "面を探しています…"),
				UiText.SnapFoundWall => ("Cabinet moved to the wall.", "已将街机贴合到墙面。", "筐体を壁に合わせました。"),
				UiText.SnapFoundFloor => ("Cabinet moved to the floor.", "已将街机放到地板。", "筐体を床に置きました。"),
				UiText.SnapFoundCeiling => ("Cabinet moved to the ceiling.", "已将街机吊到天花板。", "筐体を天井から吊り下げました。"),
				UiText.SnapNotFound => ("No surface found — move and try again.", "未找到可用表面，请移动后重试。", "平面が見つかりません。移動してやり直してください。"),
				UiText.ExternalImportHint => ("Browser downloads: Inbox → Import Files", "下载文件：放入 Inbox 后导入文件", "ダウンロード：Inbox に入れてインポート"),
				UiText.DownloadImport => ("Download & Import", "下载并导入", "ダウンロードしてインポート"),
				UiText.ImportInProgress => ("Import in progress…", "正在导入…", "インポート中…"),
				UiText.DownloadingAndImporting => ("Downloading and importing…", "正在下载并导入…", "ダウンロード・インポート中…"),
				UiText.Scanning => ("Scanning…", "正在扫描…", "スキャン中…"),
				UiText.ImportingInbox => ("Importing packages from {0}/Inbox…", "正在导入 {0}/Inbox 中的文件…", "{0}/Inbox からインポート中…"),
				UiText.Rescanning => ("Rescanning {0}…", "正在重新扫描 {0}…", "{0} を再スキャン中…"),
				UiText.MissingSongAudio => ("This song has no usable audio file (track.ogg / .mp3 / .wav).", "这首歌曲缺少可用的音频文件（track.ogg / .mp3 / .wav）。", "この楽曲には対応する音声ファイル（track.ogg / .mp3 / .wav）がありません。"),
				UiText.ChartHasNoNotes => ("Chart contains no notes.", "谱面中没有音符。", "譜面にノーツがありません。"),
				UiText.ChartParseFailed => ("Could not read chart: {0}", "无法读取谱面：{0}", "譜面を読み込めませんでした：{0}"),
				UiText.BackCheckSongFolder => ("Return to the song list and check the song folder contents.", "请返回曲库并检查歌曲文件夹。", "楽曲一覧に戻り、楽曲フォルダーの内容を確認してください。"),
				UiText.TimingOffsetNextStart => ("Timing offset applies on the next start or retry.", "判定偏移将在下次开始或重试时生效。", "判定調整は次回の開始またはリトライ時に反映されます。"),
				UiText.InvalidSongLink => ("Invalid Majdata song link.", "Majdata 歌曲链接无效。", "Majdata の楽曲リンクが無効です。"),
				UiText.CatalogQueueFull => ("Import queue is full. Try again shortly.", "导入队列已满，请稍后重试。", "インポート待ちがいっぱいです。しばらくしてから再試行してください。"),
				UiText.CatalogWaiting => ("Waiting to download…", "等待下载…", "ダウンロード待ち…"),
				UiText.CatalogDownloading => ("Downloading and checking chart…", "正在下载并检查谱面…", "譜面をダウンロードして確認中…"),
				UiText.CatalogImportFailed => ("Chart could not be imported. Choose another song or try again.", "无法导入谱面，请选择其他歌曲或重试。", "譜面をインポートできませんでした。別の楽曲を選ぶか、再試行してください。"),
				UiText.OnlineImportError => ("Online import: {0}", "在线导入：{0}", "オンラインインポート：{0}"),
				UiText.ImportingOnlineCharts => ("Importing online charts…", "正在导入在线谱面…", "オンライン譜面をインポート中…"),
				UiText.UsingOriginalSkin => ("Using original built-in art.", "正在使用内置美术。", "内蔵のオリジナルアートを使用中です。"),
				UiText.SkinAttribution => ("Skin: {0}", "皮肤：{0}", "スキン：{0}"),
				UiText.LibraryWarnings => ("Library warnings: {0}", "曲库警告：{0} 条", "ライブラリの警告：{0} 件"),
				UiText.Ready => ("Ready", "就绪", "準備完了"),
				UiText.ImportedItems => ("Items imported: {0}", "已导入 {0} 项", "インポート済み：{0} 件"),
				UiText.ImportWarnings => (" · {0} warning(s); see log", " · {0} 条警告，请查看日志", " · 警告 {0} 件（ログを参照）"),
				UiText.OnlineImportReady => ("Online import: {0} song(s) ready", "在线导入：{0} 首歌曲可游玩", "オンラインインポート：{0} 曲プレイ可能"),
				UiText.InputNotConfigured => ("Input not configured", "尚未设置输入", "入力が設定されていません"),
				UiText.InputStatus => ("Input: {0} · Contacts: {1}", "输入：{0} · 触点：{1}", "入力：{0} · 接触点：{1}"),
				UiText.AudioLoadFailed => ("Could not load audio: {0}", "无法加载音频：{0}", "音声を読み込めませんでした：{0}"),
				UiText.ScanFailed => ("Library scan failed: {0}", "曲库扫描失败：{0}", "ライブラリのスキャンに失敗しました：{0}"),
				UiText.ImportFailed => ("Import failed: {0}", "导入失败：{0}", "インポートに失敗しました：{0}"),
				_ => throw new ArgumentOutOfRangeException(nameof(key), key, null)
			};
			return Normalize(language) switch
			{
				1 => chinese,
				2 => japanese,
				_ => english
			};
		}

		public static string Format(int language, UiText key, params object[] arguments) =>
			string.Format(Get(language, key), arguments);

		/// <summary>Translate standard chart names and leave custom chart labels as authored.</summary>
		public static string DifficultyName(int language, string name)
		{
			if (Normalize(language) == 0 || string.IsNullOrEmpty(name))
				return name;

			return name.ToUpperInvariant() switch
			{
				"EASY" => Get(language, UiText.Easy),
				"BASIC" => Get(language, UiText.Basic),
				"ADVANCED" => Get(language, UiText.Advanced),
				"EXPERT" => Get(language, UiText.Expert),
				"MASTER" => Get(language, UiText.Master),
				"RE:MASTER" => Get(language, UiText.ReMaster),
				_ => name
			};
		}
	}

	/// <summary>Updates a canvas’s fixed labels and font without rebuilding its controls.</summary>
	internal sealed class UiTextBindings
	{
		readonly List<(Text label, UiText key)> _labels = new();

		public int Language { get; private set; }

		public string Get(UiText key) => UiLocalization.Get(Language, key);

		public string Format(UiText key, params object[] arguments) => UiLocalization.Format(Language, key, arguments);

		public void Bind(Text label, UiText key)
		{
			_labels.Add((label, key));
			label.text = Get(key);
		}

		public bool SetLanguage(Transform root, int language)
		{
			language = UiLocalization.Normalize(language);
			if (Language == language)
				return false;

			Language = language;
			ApplyFont(root);
			foreach (var (label, key) in _labels)
				label.text = Get(key);
			return true;
		}

		public void ApplyFont(Transform root)
		{
			Font font = UiTheme.GetFont(Language);
			foreach (Text label in root.GetComponentsInChildren<Text>(true))
				label.font = font;
		}
	}
}
