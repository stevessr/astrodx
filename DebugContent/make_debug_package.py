#!/usr/bin/env python3
"""Build the CC0 debug song package used by development builds.

The package is a .adx (zip) using the official "Multiple Levels" layout: one
folder per song, each holding `maidata.txt` + its track audio + `LICENSE.md`;
there are no loose top-level entries. AdxArchive installs every folder as its
own song and MaidataReader keeps the per-folder notice next to its track.

All bundled music is CC0; see LICENSES.md (also shipped inside every song
folder). The charts are authored by this project. Rebuilds prefer the
hash-pinned audio in src/; when a source file is missing (DebugContent/src/ is
ignored), the unchanged audio is recovered from the currently bundled
AstroDX-Debug-CC0.adx and verified against the same pin before packaging. A
track that is neither available verbatim refuses the build; there is no
network access.

The legacy diagnostic charts and audio are reproduced unchanged. Three
original practice tracks and their four difficulties are generated offline
by practice_tracks.py using the same sixteenth-note grid for sound and charts.

Usage: python3 -B DebugContent/make_debug_package.py
Output: AstroDX-Debug-CC0.adx (+ ignored src/*/maidata.txt for review)
"""

from __future__ import annotations

import hashlib
import pathlib
import tempfile
import zipfile

import practice_tracks

HERE = pathlib.Path(__file__).resolve().parent
SRC = HERE / "src"
PACKAGE = HERE / "AstroDX-Debug-CC0.adx"

# Every source audio file is hash-pinned against its reviewed CC0 origin
# (see LICENSES.md); a changed or incomplete file refuses to package.
TRACKS = {
    "CyberpunkMoonlightSonata.mp3": "c195845dab8b18c1086dafd1d70e5efd5350db3762d58a4abdaaee36bc82bff8",
    "TakeoverAbyss.mp3": "b158ac2c543c34729293caa1d4deae07492f820f8e60f276bf385b64e1296e3a",
    "MelodicEDM.wav": "4a27cb0dbf827583594f33eb33d9ae7c3b271cac890ca13353261391bf64a041",
    "MelodicSkippyEDM.wav": "f90b512173dec07d3a4ec9729c7906a53f9daba587d615ed118aa41dd8cf1b22",
    "TenseBassBoostDrums.ogg": "2e57ea1108cc3c2b7964e6582a7b3f4213b9a29170593f0156c4d5b0445ff4ef",
}

# Chart timing (mirrors the vendored SimaiSharp deserializer + this runtime's
# RhythmChart.EndTime): with {8}, a comma advances 30/BPM seconds; a hold
# [n:d] lasts (60/BPM)/(n/4)*d. Slides wait one quarter note (60/BPM) before
# the trace. First notes land `first` seconds into the clip. Full-length
# charts run at their page BPM; loop subsets run at the Fupi pack's 140 BPM
# and end before each loop's real audio (6.875 s / 13.732 s / 6.875 s).
LONG_BPM = "108"
LOOP_BPM = "140"

# Consecutive commas advance empty time slots. Sections deliberately vary in
# length to exercise taps, chords, holds, slides, chains and touch contacts.
FULL_BARS = [
    # --- taps -------------------------------------------------------------
    "1,,2,,3,,4,,",
    "5,,6,,7,,8,,",
    "1,2,3,4,5,6,7,8,",
    "8,7,6,5,4,3,2,1,",
    # --- chords -----------------------------------------------------------
    "1/5,,2/6,,3/7,,4/8,,",
    "1/3/5/7,,,2/4/6/8,,,",
    "1/2/3/4/5/6/7/8,,,,",
    # --- holds ------------------------------------------------------------
    "1h[4:1],,2h[4:1],,3h[4:1],,4h[4:1],,",
    "5h[4:2],,6h[4:2],,7h[4:1],1h[4:9],",  # 1h[4:9] = 5.04 s long hold
    # --- one slide family per step ---------------------------------------
    "1-3[8:2],,4>2[8:2],,5<7[8:2],,1^5[8:2],,",
    "2q6[8:2],,3p7[8:2],,8v4[8:2],,5V31[8:2],,",
    "2s6[8:2],,7z3[8:2],,6pp2[8:2],,7qq3[8:2],,",
    "1w5[8:6],,",  # fan
    "3-5-7[8:6],,",  # two-segment chain
    "1-3>5-7[8:6],,",  # mixed chain
    # --- touch ------------------------------------------------------------
    "A1,,A3,,A5,,A7,,",
    "B2,,B6,,C,,C,,",
    "E1,,E5,,D3,,D7,,",
    # --- touch holds ------------------------------------------------------
    "A1h[4:1],,A3h[4:1],,B4h[4:1],,D2h[4:1],,",
    # --- break / EX / mine / fireworks ------------------------------------
    "1b,,2b,,3x,,4x,,",
    "1f,,2f,,1m,,2m,,",
    "5m,,6f,,7b,,8x,,",
    "1-3b[8:2],,4>2b[8:2],,5x-7[8:2],,6f<2[8:2],,",
    # --- finale: mixed streams -------------------------------------------
    "1,2>4[8:2],,5,6-8[8:2],,3/7,,",
    "2h[4:2],,4,5<7[8:2],6,1/8,,",
    "1,3,5,7,2-6[8:4],,",
    "A1,1,2,C,3-5[8:2],,4m,,5f,,",
    "8-6-4[8:4],,2,1h[4:3],,,,,",
    "1>4[8:2],,5,6,7-1[8:4],,",
    "2,4,6,8,1/5,3/7,2b,4b,",
    "1-2-3-4[8:4],,5h[4:5],,,,",
    # --- extended finale --------------------------------------------------
    "1,,3,,5,,7,,",
    "2>8[8:4],,4,6,,",
    "1/2/3/4,,5/6/7/8,,,",
    "A2,,A6,,B3,,B7,,,",
    "1m,2m,3m,4m,5f,6f,7f,8f,",
    "1-5[8:4],,2-6[8:4],,,,",
    "3,5,7b,8x,2h[4:2],,,,,,",
]

# Short subsets for the 140 BPM loops. Slot = 30/140 s; hold [4:1] = 60/140 s.
# A slide trace ends one quarter-note delay plus its [n:d] duration after
# the head. Every tail plus first offset fits inside its loop.
LOOP_EDM_BARS = [
    "1,,2,,3,,4,,",
    "5,,6,,7,,8,,",
    "1,2,3,4,5,6,7,8,",
    "1/5,,2/6,,,",
]

LOOP_SKIPPY_BARS = [
    "1,,2,,3,,4,,",
    "5,,6,,7,,8,,",
    "1,2,3,4,5,6,7,8,",
    "1/3/5/7,,,2/4/6/8,,,",
    "1h[4:1],,2h[4:1],,3h[4:1],,4h[4:1],,",
    "1-3[8:2],,4>2[8:2],,5<7[8:2],,1^5[8:2],,",
    "1w5[8:4],,",
]

LOOP_TENSE_BARS = [
    "A1,,A3,,A5,,A7,,",
    "B2,,B6,,C,,C,,",
    "A1h[4:1],,A3h[4:1],,B4h[4:1],,,",
]

HEADER = [
    "&title={title}",
    "&artist={artist}",
    "&first=0.5",
    "&lv_5=8",
    "&des_5=AstroDX-Pico debug build",
]


def build_maidata(title: str, artist: str, bpm: str, bars: list[str]) -> str:
    lines = [line.format(title=title, artist=artist) for line in HEADER]
    lines.append(f"&inote_5=({bpm}){{8}}")
    lines.extend(bars)
    return "\n".join(lines) + "\n"


def load_track(source_name: str, folder: str, track_name: str) -> bytes:
    """Hash-verified audio bytes: prefer src/, else recover from the bundle."""
    digest = TRACKS[source_name]

    source = SRC / source_name
    if source.is_file():
        audio = source.read_bytes()
        origin = "src"
    else:
        # DebugContent/src/ is git-ignored; recover the unchanged bytes from
        # the currently bundled artifact instead of failing the rebuild.
        with zipfile.ZipFile(PACKAGE, "r") as archive:
            names = [n for n in archive.namelist()
                     if n.split("/", 1)[0] == folder and n.endswith("/" + track_name)]
            if len(names) != 1:
                raise SystemExit(
                    f"{PACKAGE.name} holds {len(names)} '{folder}/{track_name}' entries; "
                    "cannot recover an unambiguous track.* to rebuild from.")
            audio = archive.read(names[0])
            origin = PACKAGE.name

    if hashlib.sha256(audio).hexdigest() != digest:
        raise SystemExit(
            f"{origin}/{source_name} is incomplete or changed; refusing to package it.")
    return audio


def main() -> None:
    # One folder per song (official "Multiple Levels" layout). Each folder keeps
    # its audio under the canonical track.* name next to its maidata.txt and a
    # full copy of LICENSES.md as LICENSE.md.
    songs = [
        ("Cyberpunk Moonlight", "CyberpunkMoonlightSonata.mp3", "track.mp3",
         "Debug Chart (CC0)", "Joth (OpenGameArt, CC0)", LONG_BPM, FULL_BARS),
        ("Takeover", "TakeoverAbyss.mp3", "track.mp3",
         "Debug Takeover (CC0)", "Deva / Abyss (OpenGameArt, CC0)", LOOP_BPM, FULL_BARS),
        ("Melodic EDM", "MelodicEDM.wav", "track.wav",
         "Debug EDM (CC0)", "Fupi (OpenGameArt, CC0)", LOOP_BPM, LOOP_EDM_BARS),
        ("Melodic Skippy EDM", "MelodicSkippyEDM.wav", "track.wav",
         "Debug Skippy EDM (CC0)", "Fupi (OpenGameArt, CC0)", LOOP_BPM, LOOP_SKIPPY_BARS),
        ("Tense Bass Drums", "TenseBassBoostDrums.ogg", "track.ogg",
         "Debug Drums (CC0)", "Fupi (OpenGameArt, CC0)", LOOP_BPM, LOOP_TENSE_BARS),
    ]

    packed_songs = {}
    for folder, source_name, track_name, title, artist, bpm, bars in songs:
        audio = load_track(source_name, folder, track_name)
        packed_songs[folder] = (
            build_maidata(title, artist, bpm, bars),
            track_name,
            audio,
        )

    for folder, _, _, _, _, bpm, bars in songs:
        slots = sum(bar.count(",") for bar in bars)
        step = 30.0 / float(bpm)
        print(f"{folder}: bpm={bpm} sections={len(bars)} slots={slots} "
              f"timeline={slots * step:.2f}s")

    for song in practice_tracks.SONGS:
        maidata = practice_tracks.build_chart(song)
        audio = practice_tracks.build_audio(song)
        packed_songs[song.title] = (maidata, "track.wav", audio)
        print(f"{song.title}: bpm={song.bpm} bars={len(song.sections)} "
              f"difficulties={len(song.levels)}")

    for folder, (maidata, _, _) in packed_songs.items():
        (SRC / folder).mkdir(parents=True, exist_ok=True)
        (SRC / folder / "maidata.txt").write_bytes(maidata.encode("utf-8"))

    # Fixed timestamps, permissions, entry order and storage method make the bundle
    # byte-reproducible, so the build guard can pin its reviewed SHA-256.
    license_bytes = (HERE / "LICENSES.md").read_bytes()
    # The shipped archive can be an input. Replace it only after the ZIP closes.
    with tempfile.TemporaryDirectory(dir=HERE) as temporary:
        output = pathlib.Path(temporary) / PACKAGE.name
        with zipfile.ZipFile(output, "w", zipfile.ZIP_STORED) as archive:
            for folder, (maidata, track_name, audio) in packed_songs.items():
                for name, data in (
                    (f"{folder}/maidata.txt", maidata.encode("utf-8")),
                    (f"{folder}/{track_name}", audio),
                    (f"{folder}/LICENSE.md", license_bytes),
                ):
                    entry = zipfile.ZipInfo(name, date_time=(2026, 10, 29, 0, 0, 0))
                    entry.create_system = 3
                    entry.external_attr = 0o100644 << 16
                    archive.writestr(entry, data)
        output.replace(PACKAGE)
    print(f"wrote {PACKAGE} ({PACKAGE.stat().st_size} bytes)")
    print(f"SHA-256 {hashlib.sha256(PACKAGE.read_bytes()).hexdigest()}")


if __name__ == "__main__":
    main()
