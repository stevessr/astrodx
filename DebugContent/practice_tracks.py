"""Original CC0 practice music and charts, generated without external inputs."""

from __future__ import annotations

import array
import io
import re
import wave
from dataclasses import dataclass
from functools import cache

RATE = 24_000
INTRO_FRAMES = RATE
OUTRO_FRAMES = RATE // 2
SLOTS_PER_BAR = 16


@dataclass(frozen=True)
class PracticeSong:
    title: str
    bpm: int
    levels: tuple[int, ...]
    sections: str
    chords: tuple[tuple[int, ...], ...]
    lead_voice: str
    bass_steps: tuple[int, ...]
    kick_steps: tuple[int, ...]
    snare_steps: tuple[int, ...]
    motifs: tuple[tuple[tuple[int, int, int], ...], ...]
    charts: tuple[tuple[str, ...], ...]


# Chords are MIDI pitches (root plus four voicings). Each melody entry is
# (sixteenth-note onset, index into the chord, gate length in sixteenths).
# The A/B/C chart bars share their section's onsets. Each chart row is one
# 16-slot measure. Dots are rests and spaces delimit the slots.
SONGS = (
    PracticeSong(
        "Glass Tide", 112, (3, 5, 8, 10), "AABAAABCABBCA!",
        ((50, 62, 66, 69, 76), (45, 61, 64, 69, 71),
         (47, 62, 66, 71, 73), (43, 59, 62, 67, 69)),
        "bell", (0, 8), (0, 8, 14), (4, 12),
        (
            ((0, 2, 2), (2, 3, 3), (6, 4, 2), (8, 3, 2), (10, 2, 3), (14, 1, 2)),
            ((0, 1, 3), (4, 2, 2), (7, 3, 1), (8, 4, 4), (12, 3, 2), (14, 2, 2)),
            ((0, 4, 2), (2, 2, 2), (5, 3, 2), (8, 1, 2), (10, 3, 2), (13, 2, 1), (14, 4, 2)),
        ),
        (
            ("1 . . . 2 . . . 7 . . . 6 . . .",
             "8 . . . 7 . . . 3 . . . . . . .",
             "2 . . . . . . . 6 . . . 7 . . ."),
            ("1 . 3 . 8 . . . 6 . 2 . 4 . . .",
             "7h[4:1] . . . 2 . . . 4 . . . 6/3 . 8 .",
             "3 . 2 . 8 . . . Ch[4:1] . . . 6 . 4 ."),
            ("1-4[4:1] . . . 8 . 6 . . . 2 . 4/7 . 5 .",
             "5h[4:2] . 2 . 3 . . 4 . . C . 7 . 8b .",
             "8-5[4:1] . 2 . . 4 . . . . A6 . 3 . 1/7 ."),
            ("1^4[4:1] . 3 . 8 . 6 . 7 . 2 . 4/5 . 8b .",
             "6h[4:2]/2 . 4 . 1 . . 3 . . 8 . C/2 . 3b .",
             "8-5[4:1]/1 . 3 . . 2 . . 4 . A7 . 2 6 1/8 ."),
        ),
    ),
    PracticeSong(
        "Copper Relay", 144, (4, 6, 9, 11), "ABAB" "ABCC" "ABAC" "ABCB" "A!",
        ((41, 60, 63, 68, 70), (44, 60, 63, 67, 72),
         (46, 62, 65, 68, 72), (43, 58, 62, 65, 70)),
        "pluck", (0, 3, 6, 8, 11, 14), (0, 6, 8, 11), (4, 12),
        (
            ((0, 1, 2), (3, 2, 1), (6, 3, 1), (7, 4, 1),
             (8, 3, 2), (11, 2, 1), (14, 1, 1), (15, 4, 1)),
            ((0, 3, 1), (1, 2, 2), (4, 1, 2), (7, 2, 1),
             (9, 4, 2), (12, 3, 3), (15, 1, 1)),
            ((0, 2, 2), (3, 4, 1), (5, 1, 2), (8, 3, 2),
             (11, 2, 1), (13, 4, 1), (14, 3, 2)),
        ),
        (
            ("8 . . . 6 . . . 2 . . . 4 . . .",
             "2 . . . 3 . . . 8 . . . 6 . . .",
             "6 . . . 2 . . . . . . . 8 . . ."),
            ("8 . . 2 . . 6 . 3 . . 7 1 . . .",
             "2h[4:1] . . . 6 . . 3 . 8 . . 7/4 . . .",
             "6 . 5 . 3 . . . 2 . . 7 . . 1 ."),
            ("6/2 . . 7 3 . 5 . 2 . . 8 4 . 1 .",
             "2-4[4:1] . . . 8 . . 6 . 7 . . 3/5 . 1 .",
             "7h[4:2] . . 2 . 4 . . 6 . . 3 8 . 1b ."),
            ("8/1 . 7 2 6 . 3 5 4 . . 8 1 . 2/6 .",
             "2^4[4:1]/8 . 1 . 7 . . 6 . 8 . . 4/5 . 2b .",
             "7h[4:2]/1 . . 2 . 3 . . 4 . 6 2 8 3 1/5 ."),
        ),
    ),
    PracticeSong(
        "Violet Switchback", 174, (4, 7, 10, 12), "ABAB" "ACAC" "BCBC" "ABCC" "BABC" "A!",
        ((40, 59, 64, 67, 71), (36, 55, 60, 64, 69),
         (43, 59, 62, 67, 74), (38, 57, 62, 66, 69)),
        "pulse", (0, 4, 7, 8, 10, 12, 15), (0, 5, 8, 10), (4, 12, 14),
        (
            ((0, 2, 1), (1, 3, 1), (3, 4, 1), (7, 2, 1),
             (8, 3, 1), (9, 4, 2), (11, 3, 1), (15, 1, 1)),
            ((0, 4, 1), (3, 3, 1), (5, 2, 1), (7, 1, 1),
             (8, 2, 2), (11, 4, 2), (13, 3, 1), (15, 2, 1)),
            ((0, 1, 1), (1, 2, 2), (3, 3, 1), (5, 4, 2), (9, 4, 1),
             (11, 2, 1), (13, 3, 1), (15, 1, 1)),
        ),
        (
            ("3 . . . 7 . . . 2 . . . 8 . . .",
             "6 . . . 2 . . . 7 . . . 4 . . .",
             "1 . . . 8 . . . . . . . 2 . . ."),
            ("2 . 6 . 3 . . 8 4 . . . 5 . 1 .",
             "7h[4:1] . . 2 . 3 . . 8 . . 4 6 . . .",
             "1 . 8 . C . 7 . 2 . . . 6/4 . . ."),
            ("2/7 . 3 . 8 . . 4 6 2 . 5 1 . 7 .",
             "8-5[4:1] . . 2 . 3 . 4 . . 7 1 6 . 2 .",
             "4h[4:2]/8 . 7 . 6 . . . 3 8 . 2 6 . 1 ."),
            ("2/7 . 3 8 4 6 . 1 5 2 . 8 3 . 4/6 .",
             "8^5[4:1]/1 . . 2 . 3 . 4 3 . 7 1 6 3 4/8 .",
             "4h[4:2]/8 . 7 . 6 . 8 . 3 7 2 6 1 5 2b/8b ."),
        ),
    ),
)

CADENCE = (
    "1 . . . . . . . 5b . . . . . . .",
    "1 . 6 . 2 . . . 3b/7b . . . . . . .",
    "1 . 8 . 2 . 7 . 3b/6b . . . . . . .",
    "1/8 . 2 7 3 6 4 5 1b/8b . . . . . . .",
)
CADENCE_MOTIF = ((0, 1, 2), (2, 2, 1), (3, 3, 1), (4, 4, 1), (5, 3, 1),
                 (6, 2, 1), (7, 3, 1), (8, 4, 8))
MIRROR = str.maketrans("12345678", "87654321")


def build_chart(song: PracticeSong) -> str:
    lines = [f"&title={song.title}", "&artist=AstroDX-Pico", "&first=1.0",
             "&des=AstroDX-Pico practice charts"]
    for tier, (level, patterns) in enumerate(zip(song.levels, song.charts)):
        index = tier + 2  # BASIC, ADVANCED, EXPERT, MASTER
        lines.extend((f"&lv_{index}={level}", f"&inote_{index}=({song.bpm}){{16}}"))
        for bar, section in enumerate(song.sections):
            if section == "!":
                pattern = CADENCE[tier]
                accents = {step for step, _, _ in CADENCE_MOTIF}
            else:
                variant = "ABC".index(section)
                pattern = patterns[variant]
                accents = set(range(0, SLOTS_PER_BAR, 2))  # hi-hats
                accents.update(song.bass_steps + song.kick_steps + song.snare_steps)
                accents.update(step for step, _, _ in song.motifs[variant])
            cells = pattern.split()
            if len(cells) != SLOTS_PER_BAR or any(
                cell != "." and step not in accents for step, cell in enumerate(cells)
            ):
                raise ValueError(f"{song.title} inote_{index}, bar {bar + 1}: chart does not match the music")
            if bar // 2 % 2 and section != "!":
                # Reflect lanes and slide destinations. Durations in brackets stay literal.
                cells = [re.sub(r"\[[^]]+\]|[1-8]", lambda m: m[0].translate(MIRROR)
                                if len(m[0]) == 1 else m[0], cell) for cell in cells]
            lines.append(",".join("" if cell == "." else cell for cell in cells) + ",")
        lines.append("E")
    return "\n".join(lines) + "\n"


def slot_frame(step: int, bpm: int) -> int:
    # SimaiSharp: (60 / BPM) * 4 / subdivision seconds per comma. {16}
    # is one sixteenth, [4:1] is a quarter, and the default slide delay is a quarter.
    # Round each absolute timestamp so cue boundaries do not accumulate sample drift.
    return INTRO_FRAMES + (step * RATE * 60 + 2 * bpm) // (4 * bpm)


TABLE_SIZE = 1024
PEAK = 32_767


def sine(phase: int) -> int:
    # Integer Bhaskara approximation of sine. The phase table covers one period.
    half = TABLE_SIZE // 2
    x = phase % half
    product = x * (half - x)
    sample = 16 * product * PEAK // (5 * half * half - 4 * product)
    return sample if phase < half else -sample


SINE = tuple(sine(phase) for phase in range(TABLE_SIZE))
# Harmonic amplitudes and percent of the initial volume lost before release.
VOICES = {
    "bass": ((100, 22), 36),
    "pad": ((100, 12, 7), 10),
    "bell": ((100, 8, 30, 10, 13), 91),
    "pluck": ((100, 38, 23, 14, 9), 78),
    "pulse": ((100, 0, 31, 0, 13, 0, 7), 48),
}
# C4 to B4, in millihertz. MIDI pitches are transposed by powers of two.
OCTAVE = (261626, 277183, 293665, 311127, 329628, 349228,
          369994, 391995, 415305, 440000, 466164, 493883)


@cache
def waveform(voice: str) -> tuple[int, ...]:
    harmonics, _ = VOICES[voice]
    return tuple(sum(level * SINE[phase * harmonic % TABLE_SIZE]
                     for harmonic, level in enumerate(harmonics, 1)) // sum(harmonics)
                 for phase in range(TABLE_SIZE))


@cache
def synth_note(voice: str, pitch: int, frames: int) -> tuple[int, ...]:
    octave, semitone = divmod(pitch - 60, 12)
    frequency = OCTAVE[semitone]
    if octave < 0:
        frequency >>= -octave
    else:
        frequency <<= octave
    table = waveform(voice)
    increment = (frequency * TABLE_SIZE << 16) // (RATE * 1000)
    attack = min(frames // 4, RATE // (20 if voice == "pad" else 200))
    release = min(frames // 2, RATE // (8 if voice == "pad" else 24))
    _, decay = VOICES[voice]
    return tuple(table[(frame * increment >> 16) % TABLE_SIZE]
                 * min(100, 100 * frame // attack, 100 * (frames - frame) // release)
                 * (100 - decay * frame // frames) // 10_000 for frame in range(frames))


@cache
def drum(kind: str) -> tuple[int, ...]:
    length_ms = {"kick": 175, "snare": 112, "hat": 44}[kind]
    frames = RATE * length_ms // 1000
    noise_state = 0x39B4FA89
    previous_noise = 0
    phase = 0
    result = []
    for frame in range(frames):
        noise_state = (1_664_525 * noise_state + 1_013_904_223) & 0xFFFFFFFF
        noise = (noise_state >> 16) - 32_768
        if kind == "kick":
            frequency = 44 + 112 * max(0, frames - 3 * frame) ** 2 // frames**2
            sample = (9 * SINE[(phase // RATE) % TABLE_SIZE] + noise) // 10
            phase += frequency * TABLE_SIZE
        elif kind == "snare":
            body = SINE[(frame * 188 * TABLE_SIZE // RATE) % TABLE_SIZE]
            sample = (3 * noise + body) // 4
        else:
            sample = (noise - previous_noise) // 2
        previous_noise = noise
        result.append(sample * min(1_000, frame * 32) * (frames - frame) ** 2
                      // (1_000 * frames**2))
    return tuple(result)


def mix(samples: list[int], start: int, clip: tuple[int, ...], level: int) -> None:
    for offset, sample in enumerate(clip):
        samples[start + offset] += sample * level // 100


def build_audio(song: PracticeSong) -> bytes:
    end_frame = slot_frame(len(song.sections) * SLOTS_PER_BAR, song.bpm)
    samples = [0] * (end_frame + OUTRO_FRAMES)
    for step in (-8, -4):
        start = slot_frame(step, song.bpm)
        if start >= 0:
            mix(samples, start, drum("hat"), 20)

    for bar, section in enumerate(song.sections):
        bar_step = bar * SLOTS_PER_BAR
        final = section == "!"
        variant = 0 if final else "ABC".index(section)
        chord = song.chords[0 if final else bar % len(song.chords)]

        def tone(step: int, gate: int, pitch: int, voice: str, level: int) -> None:
            start = slot_frame(bar_step + step, song.bpm)
            frames = slot_frame(bar_step + step + gate, song.bpm) - start
            mix(samples, start, synth_note(voice, pitch, frames), level)

        bass_steps = (0, 8) if final else song.bass_steps
        for step, stop in zip(bass_steps, bass_steps[1:] + (SLOTS_PER_BAR,)):
            tone(step, stop - step, chord[0] + (12 if section == "C" and step >= 8 else 0), "bass", 24)
        for pitch in chord[1:4]:
            tone(8 if final else 0, 8 if final else 16, pitch - 12, "pad", 7 if section == "B" else 10)

        motif = CADENCE_MOTIF if final else song.motifs[variant]
        for step, degree, gate in motif:
            pitch = chord[degree] + (12 if section == "C" and degree < 3 else 0)
            tone(step, gate, pitch, song.lead_voice, 28 if step % 4 == 0 else 22)

        kick_steps = (0, 8) if final else song.kick_steps
        snare_steps = (4,) if final else song.snare_steps
        hat_steps = range(0, 8 if final else SLOTS_PER_BAR, 2)
        for kind, steps, level in (("kick", kick_steps, 35), ("snare", snare_steps, 24), ("hat", hat_steps, 17)):
            for step in steps:
                mix(samples, slot_frame(bar_step + step, song.bpm), drum(kind),
                    level if step % 4 == 0 else level * 3 // 4)

    # Normalize each mix to leave headroom. wave handles the PCM file byte order.
    peak = max(abs(sample) for sample in samples)
    pcm = array.array("h", (sample * 27_000 // peak for sample in samples))
    output = io.BytesIO()
    with wave.open(output, "wb") as wav:
        wav.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        wav.writeframes(pcm.tobytes())
    return output.getvalue()
