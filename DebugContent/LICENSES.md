# Debug bundle licenses and provenance

All eight bundled songs and their practice and diagnostic charts are available
under Creative Commons CC0 1.0 Universal. The five sourced tracks were verified
from their OpenGameArt source pages on 2026-10-29. CC0 permits copying, modifying
and redistributing these works, including in a player build.
[License deed](https://creativecommons.org/publicdomain/zero/1.0/) ·
[Legal code](https://creativecommons.org/publicdomain/zero/1.0/legalcode)

## Music: Cyberpunk Moonlight Sonata v2

- Author: **Joth**, as credited by the original upload.
- Source page: https://opengameart.org/content/cyberpunk-moonlight-sonata
- Download: https://opengameart.org/sites/default/files/Cyberpunk%20Moonlight%20Sonata%20v2.mp3
- License: **Creative Commons CC0 1.0 Universal**.
- The source page states: "Attribution appreciated, but not required".
- Download verified 2026-10-29: 2,338,920 bytes, complete MP3, unchanged audio.
- Original MP3 SHA-256: `c195845dab8b18c1086dafd1d70e5efd5350db3762d58a4abdaaee36bc82bff8`.
- The source page tags the music at 108 BPM. The chart is an independently
  authored feature-coverage chart, not an official or precision-mapped chart.

## Music: Takeover

- Author: **Deva**, credited on the page as "Abyss".
- Source page: https://opengameart.org/content/kuesopop-takeover-electronic-music
- Download: https://opengameart.org/sites/default/files/Takeover%20-%20Abyss_0.mp3
- License: **Creative Commons CC0 1.0 Universal**.
- The source page states: "Feel free to download and use - need no permission".
- Download verified 2026-10-29: 4,205,262 bytes, complete MP3, unchanged audio
  (210.26 s, 44.1 kHz stereo).
- Original MP3 SHA-256: `b158ac2c543c34729293caa1d4deae07492f820f8e60f276bf385b64e1296e3a`.

## Music: Melodic EDM Loops (3 tracks)

- Author: **Fupi**.
- Source page: https://opengameart.org/content/melodic-edm-loops
- Download: https://opengameart.org/sites/default/files/melodicedmloops.zip
- License: **Creative Commons CC0 1.0 Universal**.
- The page tags the pack at 140 BPM. Loops are used as-is (unchanged bytes);
  the debug charts are feature-coverage charts, not precision song maps.
- Zip verified 2026-10-29, complete, unchanged files:
  - `MelodicEDM.wav`: 1,212,898 bytes,
    SHA-256 `4a27cb0dbf827583594f33eb33d9ae7c3b271cac890ca13353261391bf64a041`
    (6.875 s loop).
  - `MelodicSkippyEDM.wav`: 2,422,498 bytes,
    SHA-256 `f90b512173dec07d3a4ec9729c7906a53f9daba587d615ed118aa41dd8cf1b22`
    (13.732 s loop).
  - `TenseBassBoostDrums.ogg`: 172,360 bytes,
    SHA-256 `2e57ea1108cc3c2b7964e6582a7b3f4213b9a29170593f0156c4d5b0445ff4ef`
    (6.875 s loop).

## Original synth practice tracks

The project composed and synthesized these tracks and authored their charts for
this bundle. The compositions, recordings and chart data are dedicated to the
public domain under CC0 1.0 Universal. No external samples or game assets are
used.

| Song and folder | Music | BPM | WAV duration | BASIC / ADVANCED / EXPERT / MASTER |
| --- | --- | ---: | ---: | --- |
| Glass Tide | Bell melody, soft chords and half-time drums | 112 | 31.50 s | 3 / 5 / 8 / 10 |
| Copper Relay | Muted synth plucks and syncopated bass | 144 | 31.50 s | 4 / 6 / 9 / 11 |
| Violet Switchback | Pulse synth and fast breakbeat | 174 | 31.84 s | 4 / 7 / 10 / 12 |

Rebuild from the source tree with `python3 -B DebugContent/make_debug_package.py`.
The Python standard library generates the practice audio as 24 kHz mono 16-bit
PCM WAV using fixed integer synthesis. The same sixteen-slot measure grid drives
the music and the four independently playable difficulties. New charts build
from beat taps through syncopation, holds, chords, touch notes and slides. The
five sourced tracks and their original diagnostic maidata are included verbatim.

## Diagnostic charts (CC0)

Each `maidata.txt` in the bundle is newly authored for this project's debugging
workflow and is made available under CC0 1.0 Universal:
https://creativecommons.org/publicdomain/zero/1.0/

The diagnostic charts exercise taps, chords, holds, touch and touch-holds,
slide families and chains, break, EX, mines and fireworks.

Duration-specific charts: the two long MP3s carry the full-length diagnostic
chart (Cyberpunk Moonlight at its page-documented 108 BPM; Takeover at the
Fupi pack's documented 140 BPM), while each short Fupi loop carries a shortened
diagnostic subset at that same 140 BPM. Every chart — including hold tails and
slide intro delays — finishes before its own audio ends, so the whole chart is
playable inside the real clip length.

## Bundle boundary

`AstroDX-Debug-CC0.adx` contains one folder per song (`maidata.txt` +
`track.mp3`/`track.wav`/`track.ogg` + `LICENSE.md`, a full copy of this
notice). Only this reviewed bundle is permitted in a Development Build; the
build guard checks its SHA-256. Release builds reject the debug staging folder.
All other songs/skins remain external user content and must not be bundled or
redistributed without their own appropriate permission.
