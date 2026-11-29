> [!WARNING]
> ### This GitHub repository is the ONLY official source for downloading the game.
> AstroDX is **100% free**, and will never require payment from you.  
> If you purchased this game from any third-party website, store, or seller, you have been misled. These entities are not authorized to distribute or monetize this work. Request a refund immediately through the platform/store where you made the purchase. Report the listing to the platform's support team to help prevent further scams.

# AstroDX
![Downloads](https://img.shields.io/github/downloads/2394425147/maipaddx/total?label=Android)
![GitHub release (latest by date)](https://img.shields.io/github/v/release/2394425147/astrodx?label=Stable)  
[![Discord](https://dcbadge.limes.pink/api/server/6fpETgpvjZ?style=flat)](https://discord.gg/6fpETgpvjZ)

AstroDX (Formerly MaipadDX) is a mobile maimai simulator intended for those who do not yet have access to a cabinet, those who want to practice, and everyone interested in maimai who otherwise could not play the arcade game.  
This game is a clean-room implementation of maimai, and has been developed without using any use of original arcade data.

# Open-source projects

- Simai serializer/deserializer: [SimaiSharp](https://github.com/reflektone-games/SimaiSharp)
- Gameplay logic: [AstroDX core-dump](https://github.com/2394425147/maipaddx/tree/main/core-dump)

We intended to open-source AstroDX after publishing to the iOS/Android app stores. Paid assets will be excluded to comply with licenses.

# PICO Unity port status

## Interface and cabinet controls on PICO

AstroDX PICO 0.4.0 follows the headset language on first launch for English,
Simplified Chinese, and Japanese. Change it from **Settings ▸ Language**.
The eight outer buttons depress while held and return when released.
**Button volume** adjusts their mechanical feedback separately from **Hit sounds**.
Turn on **Mirror right cabinet** to show the same playfield on the right side.

## Online chart import on PICO

On PICO, open **Online Import** from the separate download block at the top of
**Songs**. Choose a recommended Majdata.Net chart and press **Download & Import**.
The status bar shows chart and audio transfer progress separately (or received
KiB when the server does not report a length), followed by validation and import.
Installed Majdata charts are marked **Downloaded** and cannot be queued again
from the catalog. **Back** returns to the song library.

Use the source tabs at the top of the download menu to browse **Majdata.Net**,
[**INOTE**](https://adxdls.saop.cc/en/charts), [**AWMC-MaiArchive**](https://download.wmc.pub/en/)
or [**TaloBot**](https://adx.talobot.top/). Every shop tab lists the shop's own catalog (the whole
INOTE archive, AWMC's song index and TaloBot's chart list). The **Majdata.Net** tab browses the
site's own directory - the whole 20,500-chart catalogue, a page at a time, not just the shipped
recommendations - and every tab has a **Search** button in the list header: press it and an input
bar pops up over the panel, already focused, so the headset's system keyboard opens and the list
filters as you type. The bar clears and closes itself when you move to a tab without a list.

Selecting a chart downloads it straight from the shop — TaloBot's chart repo, INOTE's per-chart
file table and AWMC's single-song API all serve files the game fetches itself, packs as `.adx` and
imports like any Inbox package, with the download progress shown in the status bar. Charts whose
shop does not expose a direct file still open that chart's own download page in the headset
browser. Under **More sources**, select a site and open its download page. Options include
[Mai2](https://mai2.moant.cn/), [Majdata.Net](https://majdata.net/),
[Fanmade Portal](https://fanmadeportal.com/top/) and [SimaiHub](https://simaihub.dev/).
For content you have permission to use, put the compatible chart-and-audio
package into `AstroDX/Inbox/` and choose **Songs ▸ Import Files**.
The optional [PICO web catalog](https://stevessr.github.io/astrodx/online-import/?platform=pico)
still supports handoff for other Majdata.Net song links.

### Personal bests on PICO

Every finished run is filed against its song folder and difficulty name, so the game remembers what
you have cleared. A record only moves when a run beats it on achievement, and the first run on a chart
always counts.

The results panel says which happened: **NEW RECORD** when an earlier best stood before it,
**FIRST CLEAR** the first time a chart is finished, and **Best x.xxxx%** keeps the standing record
visible underneath so an improvement and a plateau are easy to tell apart.

The table is written to `AstroDX/records.json` through a temporary file, so losing power mid-write
leaves the previous table intact. A missing, unreadable or older-format file starts an empty table
instead of stopping the game.

### Snapping the cabinet to a real surface

If the headset has scene understanding, press either **grip** while no chart is running and the
cabinet is placed against the surface you are facing:

- **Wall** — the playfield stands upright flat against that wall, one reach in front of the player.
- **Floor** — the playfield stands on the floor at chest height, one reach ahead of the facing.
- **Ceiling** — the playfield hangs below the ceiling, tilted down toward the player.

Only floor, wall and ceiling planes are considered; desks, doors and windows are ignored because they
are the wrong surfaces to play a cabinet against. The room is sampled on demand, once per press:
the scene provider starts for that sample and stops again, so nothing is meshed if the button is never
used, and a device without scene data simply leaves the cabinet where it was.

### Skins on PICO

**Skins** offers the original look plus five note-color presets: **DX Arcade** (the cabinet's own
pink/yellow/gold/cyan palette), **MaiDXR VR** (that clone's brighter, screen-tuned take), **FiNALE
Classic** (the pre-DX warmer reds and green slides) and the two house designs **Aurora** and **Ember**.
The presets use AstroDX's
[official skin manifest fields](https://wiki.astrodx.com/en/skin-creation/manifest).
Use **Skins ▸ Import Files** for compatible skin ZIPs placed in `AstroDX/Inbox/`,
or place an extracted custom skin folder containing `skin.json` in
`AstroDX/Skins/` and rescan. No third-party skin textures are bundled.

## Online chart import on Linux

Open [AstroDX Online Import](https://stevessr.github.io/astrodx/online-import/)
from the Songs menu or in a browser. Choose a community chart, or paste a
Majdata.Net song link, and click **Import to AstroDX**. The game checks the
chart and selects it in Songs. If a chart is playing, the import waits until
you return to the library.

To set up another Linux x86_64 machine, open the project with Linux x86_64 as
the active Unity build target. Run **AstroDX ▸ Build Linux Development Player**,
then register the browser link using the installer:

```sh
./Tools/OnlineImport/install.sh "$PWD/AstroDX-Pico-Unity/Builds/Linux/AstroDX.x86_64"
```

The importer fetches the chart and media from Majdata.Net when requested.
The browser may ask before opening the local AstroDX handler the first time.

## PICO preview downloads

The [PICO menu preview](https://github.com/stevessr/astrodx/releases/tag/pico-menu-preview-v0.1.0)
is an unofficial development build for PICO 4 Ultra with PICO OS 5.14.0 or newer.
It includes the arcade-style selection menu, score results, and eight CC0 practice
and debug songs. The virtual playfield works without the optional imported cabinet model.

- [PICO preview APK](https://github.com/stevessr/astrodx/releases/download/pico-menu-preview-v0.1.0/AstroDX-Pico.apk)

- [Open Rhythm practice pack](https://github.com/stevessr/astrodx/releases/download/pico-menu-preview-v0.1.0/AstroDX-Open-Rhythm-01.adx)
  adds six tracks and 18 Simai charts. The archive includes source links, credits and licenses.

- [Majdata.Net](https://majdata.net/) hosts community-authored maimai charts.
  Check each chart’s download availability and the music and chart permissions.
  To import a compatible package on PICO, place it in the application’s `AstroDX/Inbox/`
  folder and choose **Import & Refresh** from the Songs menu.

- [AstroDX-Pico-Unity/](AstroDX-Pico-Unity) is an initialized Unity 6000.3.27f1 URP project targeting Android, recorded in `AstroDX-Pico-Unity/.pico-cli/config.json` (`mode=picoxr`, `devices=["pico 4 ultra"]`, `business_type=toC`, `pico_unity_init_completed=true`).
- Installed SDK: `com.unity.xr.picoxr` 3.4.0 from the official [PICO Unity Integration SDK](https://github.com/Pico-Developer/PICO-Unity-Integration-SDK) `release_3.4.0` tag, plus `com.unity.ai.assistant` 2.21.0-pre.2. The OS6-only `com.bytedance.pico.xr` 6.1.1 toolchain (SpatialAdapter/MCP Extensions) was removed after verification: PICO OS 6 runs only on PICO Space Pro/new Emulator, while PICO 4 Ultra is supported on PICO OS 5.14.0+ via Integration SDK 3.4.0.
- Runtime verification requires a PICO 4 Ultra on OS 5.14.0+. APK installation, foreground startup, binocular library rendering and five-song import have been observed on a PICO A9210. Native menu input and gameplay touch latency require separate hardware validation; startup alone does not establish working controls.
- The missing gameplay/input/UI sources were reconstructed under `AstroDX-Pico-Unity/Assets/AstroDX/` (namespace `AstroDX.Runtime`): gameplay engine with all 12 slide families and public scoring, official MIT-licensed [SimaiSharp](https://github.com/reflektone-games/SimaiSharp) vendored at commit `9fe61f0560a7ea7ca6d3765ee4a023b4493c8b2a` (`Assets/ThirdParty/SimaiSharp/`), secure ADX/ZIP content importer, PICO OS 5 native hand input (`AstroDX.Pico`), and the full play/render/audio UI flow. Reconstructed timing windows, board radii and visual constants are documented approximations, not binary parity with the original app.
- Paid/user-owned songs and skins are **not distributed** with this repository or player builds. Users extract/export their own lawful copies and import them into `Android/data/com.astrodx.pico/files/AstroDX/` (`Songs/`, `Skins/`, or `.adx`/`.zip` packages in `Inbox/`). The sole bundled-media exception is the reviewed **eight-song CC0 practice and debug package**, permitted only in Editor/Development workflows below. Release builds use external song content.
- Hand tracking must be enabled via the PICO Inspector (`Assets/Resources/PXR_ProjectSetting.asset`, Hand Tracking checkbox). It is now enabled and saved (`handTracking=1`). The build command still checks this prerequisite and never changes the SDK setting itself.
- Editor workflow: run **AstroDX ▸ Create or Open Game Scene** (creates/saves `Assets/AstroDX/Scenes/AstroDX.unity`, wires the camera/tracking root/board/input/app, sets `com.astrodx.pico`), then Play; or use **AstroDX ▸ Build Android Development APK**. The EditMode suite covers gameplay/input/content, direct-touch menu presses (press bands, cancel-on-loss, disabled controls, independent fingers), debug-import idempotence, user-content preservation, tamper rejection and development/release resource boundaries.

## Cabinet and menu controls

- With the optional local cabinet model installed, the scene displays the `DX Unity` model from the MIT-licensed
  [MaiDXR](https://github.com/xiaopeng12138/MaiDXR) project is posed from the board transform, with the
  game's playfield (Tap ring = playfield radius 1) landing on the cabinet's P1 panel (model button ring
  radius 0.3226 m, panel lean-back 20°). Board defaults match the model 1:1 (radius 0.32 m,
  distance 0.80 m, vertical −0.45 m, tilt 20°); any other board radius scales the cabinet by the same
  factor, so playfield and cabinet always agree. **Settings ▸ Cabinet size** is that knob: it shows the
  playfield radius in metres plus the factor against the real cabinet (1.00× is a 1:1 cabinet), so
  pressing − or + zooms the whole cabinet in the room without ever pulling the notes off the panel.
  Model provenance and local edits:
  [`AstroDX-Pico-Unity/Assets/AstroDX/Art/Cabinet/SOURCE.md`](AstroDX-Pico-Unity/Assets/AstroDX/Art/Cabinet/SOURCE.md).
- **Direct touch, no rays:** a fingertip or a controller body ("hand ball") touches a
  panel control when it comes within 2.2 cm of the panel plane while inside a control's rect, and lifts
  when it moves past 5.5 cm or leaves the control. A control fires after a double tap: two fingertip
  contacts on it within 0.5 s (one finger twice, or two fingers once each). A held finger never fires;
  pause answers on the first contact, and drag-capable controls (the pause layout editor and the search
  field) press immediately. Hand tracking must be active on the headset for hands to work.
- **Desktop:** mouse clicks the world-space canvas through the Input System UI module.
- **Grip** (either controller, while no chart is running) re-seats the cabinet on the surface the
  player faces -- see *Snapping the cabinet to a real surface* above.
- Every touch point must observe a clean, non-touching frame before it can press; tracking loss,
  disabled controls, hidden panels and missing sources cancel presses without clicks, so a hand that
  appears inside the panel (or a controller that wakes up on it) can never phantom-click.
- The menu and HUD share the panel plane a few centimetres in front of the board, so gameplay slides
  and menu touches use one consistent geometry; the HUD (score, pause) floats above the cabinet.
- **Display mode** (**Settings ▸ Display**, Panel / Screen) chooses which plane the playfield lives on.
  Panel keeps the table-top machine: the board lies in the room's plane and menus ride on the panel.
  Screen stands the board upright 0.62 m in front of the player and 0.16 m below eye level - the
  cabinet's stance - and raises a second menu plane with it: a console ledge under the display
  (Songs / Skins / Settings / Back) tilted up toward the hands. Switching is a 0.42 s eased swing
  between the two poses, scored with a procedural two-note ready chime; returning to Panel lands on
  the pose you left.
- Screen mode dresses the field as a display: a rim that breathes and pulses in the grade colour of
  every judgement, a full-face wash on hits, a scan band that sweeps bottom-to-top for boot and for
  BREAKs, and a track banner (title over difficulty) that fades in under the field and clears itself.
- **Settings** pages its rows eight per column per page; the `‹ 1/2 ›` pager at the bottom of either
  card flips both columns together and opening Settings starts on page one. Rows are 54 px tall with
  33 px labels, sized for arm's-length reading.
- The pause button lives where the player puts it: **Settings ▸ EDIT Ⅱ** opens a placement page with the
  in-play HUD drawn as a smaller board. Tap the board to drop the Ⅱ marker, drag it to fine-tune, or use
  the preset cells, the X / Y sliders and their − / + nudges; **Reset** restores the shipped bottom-right
  corner. **OK** closes the page, and the HUD opens with that position next time.
- Existing saved scenes automatically gain the controller touch source at startup. No XR provider,
  package, controller prefab or gameplay fingertip gate is changed.


## Bundled debug music (Editor / Development Build only)

The repository includes [`DebugContent/AstroDX-Debug-CC0.adx`](DebugContent/AstroDX-Debug-CC0.adx)
with **eight songs and 17 Simai charts**. Music credits and licenses are recorded
in [LICENSES.md](DebugContent/LICENSES.md). The practice tracks are
**Glass Tide** (112 BPM), **Copper Relay** (144 BPM) and **Violet Switchback**
(174 BPM). Each has BASIC, ADVANCED, EXPERT and MASTER charts. The other five
songs are the original debug set.

- **Joth — Cyberpunk Moonlight Sonata v2** ([page](https://opengameart.org/content/cyberpunk-moonlight-sonata),
  CC0), MP3, with the full diagnostic **Debug Chart (CC0)**.
- **Deva / Abyss — Takeover** ([page](https://opengameart.org/content/kuesopop-takeover-electronic-music),
  CC0), MP3, with the full diagnostic chart.
- **Fupi — Melodic EDM Loops** ([page](https://opengameart.org/content/melodic-edm-loops),
  CC0): three WAV/OGG loops (`Melodic EDM`, `Melodic Skippy EDM`, `Tense Bass Drums`)
  with shortened debug charts.

The five debug charts exercise gameplay features. The long MP3s cover all
five note kinds, the 12 slide families and slide chains. The original practice
charts follow the beat of their own tracks and increase in density and pattern
complexity across difficulties. Each song folder includes a `LICENSE.md`.

- **Editor:** open/create the game scene and press Play. The app imports the reviewed
  package directly from repository `DebugContent/`; no manual Inbox copy is needed.
  The saved scene starts the app at runtime; generated UI/audio objects are no longer
  baked into the scene by the scene-generation command.
- **Android:** use **AstroDX ▸ Build Android Development APK**. After the normal
  preflight checks, this command temporarily stages only the exact hash-pinned bundle
  in `Assets/StreamingAssets/Debug/`, then removes its own staged files after success
  or failure. It refuses to overwrite/delete pre-existing staging content. The output
  is `AstroDX-Pico-Unity/Builds/Android/AstroDX-Pico.apk`. This Development-only command
  temporarily uses Android's debug signing key and restores the previous custom-keystore
  preference in `finally`; it neither needs nor changes release signing credentials.
- On the first launch of that bundle revision, the app streams it to a private temporary
  file, verifies its SHA-256, and uses the existing secure archive importer. It does
  **not** consume the user's Inbox or overwrite existing songs. A successful import
  records `AstroDX/DebugSeed/<bundle-sha256>.done`; subsequent launches do not duplicate
  the songs or recreate them after the user deletes them. A library with the previous
  five-song marker imports only the three new practice tracks.
- **Release builds:** the seed code is compiled out, and the build guard rejects the
  entire debug staging folder. Development builds also reject any extra file or
  modified bundle there; the folder is not a general exception for downloaded music.
  Existing external library files are not deleted when changing build types.
- **AstroDX ▸ Validate Debug Bundle Staging** checks development acceptance, release
  rejection and staging cleanup without building an APK. The archive can be reproduced
  offline with `python3 DebugContent/make_debug_package.py` — it reads the hash-pinned
  audio from `DebugContent/src/` or, when that ignored folder is absent, recovers and
  re-verifies the unchanged bytes from the current `AstroDX-Debug-CC0.adx`; changing
  the bundle requires reviewing the resources and updating `DebugBundle.Sha256` / `Length`.
  The new practice tracks are synthesized by the generator during the build.

External Simai collections can use wrapper folders inside `.adx`, `.zip` or
`.adx.zip`. Put packages in `Inbox/` and select **Import & Refresh**. The
selected song and difficulty are retained when they are still present after a
rescan. For a song with more than five charts, use the arrows on its difficulty
card to reach the remaining charts.

### Android build path requirement

Unity's Android tools reject non-ASCII project paths, including this checkout's
parent directory. Build from an ASCII-only **copy**, preserving the original:

```bash
mkdir -p /tmp/astrodx-build/AstroDX-Pico-Unity /tmp/astrodx-build/DebugContent
rsync -a --exclude=Library --exclude=Temp --exclude=Logs --exclude=Builds \
  AstroDX-Pico-Unity/ /tmp/astrodx-build/AstroDX-Pico-Unity/
rsync -a --exclude=src DebugContent/ /tmp/astrodx-build/DebugContent/
/home/steve/Unity/Hub/Editor/6000.3.27f1/Editor/Unity \
  -projectPath /tmp/astrodx-build/AstroDX-Pico-Unity -buildTarget Android \
  -batchMode -nographics -executeMethod AstroDX.Editor.ProjectCommands.BuildAndroid \
  -quit -logFile /tmp/astrodx-android-build.log
```

Close the Editor before copying so the Inspector settings are saved. The sibling
`DebugContent/` directory must accompany the project copy. Copy the resulting APK
back from the ASCII workspace's `Builds/Android/` directory as needed.


Verified in Unity batch mode: **55/55 EditMode regressions**, including eleven
direct-touch press/release/cancel cases (press bands, lift-over-control clicks,
slide-off cancels, tracking-loss rearm, disabled controls, independent fingers) and the
development/release staging boundaries.
A separate runtime-path smoke imported
all five songs through `DebugContentDelivery`, decoded MP3/WAV/OGG through
`AudioFileLoader` with non-silent PCM, parsed each chart, confirmed each chart ends
before its audio, and completed each chart through `GameplayEngine`. Per-song
licenses survived installation; a second seed install was a no-op. Offline rebuilding
with no `src/` directory reproduced the exact archive bytes.
The actual saved scene also passed a synthetic touch smoke:
Library → Difficulty → Playing with decoded audio → Pause → Library, injecting
world-space touch points in front of the real buttons on the cabinet panel — the same
geometry a fingertip produces — through `MenuTouchRouter`, with real UGUI button
events and application callbacks, not direct phase changes.
That smoke ran on the cabinet rework as well: with the model present, the plate tilted 20° and the
menu laid on the cabinet's P1 panel, a fingertip-shaped touch point in front of each real button drove
Library → song row → difficulty row → Playing (decoded audio) → HUD Pause → Pause panel → Library
again. It exercises the template's real canvas, buttons and callbacks, not direct phase changes — but
it is still a synthetic touch point, not native hand hardware input.
The ARM64 Development APK was built successfully from an ASCII-only workspace,
copied to `AstroDX-Pico-Unity/Builds/Android/AstroDX-Pico.apk`, and verified with
`aapt` and `apksigner`: `com.astrodx.pico`, version `0.1.0`, minimum API 29,
target API 36, Android Debug signer, APK v2 signature valid. The APK's
`assets/Debug/AstroDX-Debug-CC0.adx` matches the reviewed five-song bundle hash.
The initial APK was installed successfully on the PICO A9210 at `192.168.3.52:5555`.
Its process reached the foreground, a headset screenshot showed the five-song library,
and all 15 installed song/chart/license file hashes matched the bundle. The seed marker
listed exactly five installed folders. The user then reported that neither controllers
nor hands could operate the menus, and asked for the maimai cabinet with hands touching
the panel directly; the cabinet-and-touch rework above is the answer to that report.
The cabinet-and-touch APK was rebuilt from the ASCII workspace (189,847,066 bytes,
SHA-256 `27bf0c97718444edd4bb76b23a4eddef169f92a9bba1fcad70902bbf96f1aae2`), verified
with `apksigner` (Android Debug signer, APK v2 valid), confirmed to contain the cabinet
model payload (`DX Unity` node names inside the built data), and copied to
`AstroDX-Pico-Unity/Builds/Android/AstroDX-Pico.apk`.
A wearer's own hand/controller touches on the headset are still the missing evidence:
the touch geometry is proven by the automated smokes and the model cannot be validated
from a desktop, so treat launch checks as wiring checks, never as touch confirmation.

# Q&A

## How do I download the iOS version?

> [!IMPORTANT]  
> Only 10k users can be in a group at any time. Don't join multiple groups if you joined one already.

Join the testing program through [TestFlight](https://invite.astrodx.com). 

Our [Discord server](https://discord.com/channels/892807792996536453/1210127565986205726/1210428179001380946) also offers a live tracker of available seats.

## How do I get songs/levels?

- [Installation Guide for Android](https://wiki.astrodx.com/en/install/android)
- [Installation Guide for iOS/iPadOS](https://wiki.astrodx.com/en/install/ios)

## Can I play converts from maimai?

We **don't recommend** doing this, as it violates SEGA's policies.

## I'm having some issues...

> [!TIP]
> Writing your issue in English allows more people to understand and help you.  
> We also recommend searching for other people's issues for solutions first.

Open an issue [here](https://github.com/2394425147/astrodx/issues), or join our [Discord server](https://discord.gg/6fpETgpvjZ) to talk about it.

## 問題が発生した場合

> [!TIP]
> イシューを英語で記載すると、より多くの人が理解し、助けてくれるでしょう。

[こちらから](https://github.com/2394425147/astrodx/issues)イシューを提出するか、[Discordサーバー](https://discord.com/channels/892807792996536453/1210127565986205726/1210428179001380946)に参加して相談してください。

## 我遇到了問題！

> [!TIP]
> 我們强烈建議提供英文翻譯（或綫上翻譯），以便其他人理解，并幫助到你。我們也建議搜索現有的issue，以避免重複或疑慮。

在[這裏](https://github.com/2394425147/astrodx/issues)提交你的issue，或在我們的[Discord伺服器](https://discord.gg/6fpETgpvjZ)上一起討論。

中文上手指南：[虚拟投币、暂停键布局和双手机台定位](docs/街机操作.md)。
