#!/usr/bin/env python3
"""Compare synchronized, lossless 16-bit PCM cabinet cues without resampling."""
import argparse
import json
from pathlib import Path
import wave

import numpy as np


def read_pcm(path):
    with wave.open(str(path), "rb") as source:
        if source.getsampwidth() != 2 or source.getcomptype() != "NONE":
            raise ValueError(f"{path}: expected uncompressed signed 16-bit PCM")
        shape = source.getframerate(), source.getnchannels()
        count = source.getnframes()
        data = np.frombuffer(source.readframes(count), dtype="<i2").astype(np.int32)
    if count < 1 or data.size != count * shape[1]:
        raise ValueError(f"{path}: empty or truncated PCM payload")
    return shape, data.reshape(count, shape[1])


def first_onset(samples, threshold):
    indices = np.flatnonzero(np.max(np.abs(samples), axis=1) >= threshold)
    return int(indices[0]) if indices.size else None


def compare(reference, candidate, threshold):
    expected_format, expected = read_pcm(reference)
    actual_format, actual = read_pcm(candidate)
    if expected_format != actual_format:
        raise ValueError("sample rates or channel counts differ; comparison does not resample or remix")
    rate, channels = expected_format
    overlap = min(len(expected), len(actual))
    errors = np.abs(expected[:overlap] - actual[:overlap])
    nonmatching = int(np.count_nonzero(np.any(errors != 0, axis=1)))
    missing = abs(len(expected) - len(actual))
    a, b = first_onset(expected, threshold), first_onset(actual, threshold)
    return {
        "sample_rate": rate,
        "channels": channels,
        "reference_frames": len(expected),
        "candidate_frames": len(actual),
        "different_frames": nonmatching + missing,
        "unpaired_frames": missing,
        "overlap_max_absolute_error_pcm": int(errors.max()),
        "overlap_rms_error_pcm": float(np.sqrt(np.mean(np.square(errors, dtype=np.float64)))),
        "onset_threshold_pcm": threshold,
        "reference_onset_frame": a,
        "candidate_onset_frame": b,
        "candidate_onset_delay_ms": (b - a) * 1000 / rate if a is not None and b is not None else None,
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("reference", type=Path)
    parser.add_argument("candidate", type=Path)
    parser.add_argument("--onset-threshold", type=int, default=256,
                        help="first absolute sample at or above this PCM amplitude (default: 256)")
    args = parser.parse_args()
    if not 1 <= args.onset_threshold <= 32768:
        parser.error("--onset-threshold must be between 1 and 32768")
    try:
        report = compare(args.reference, args.candidate, args.onset_threshold)
    except (OSError, ValueError, EOFError, wave.Error) as error:
        parser.error(str(error))
    print(json.dumps(report, ensure_ascii=False))
    return int(report["different_frames"] != 0)


if __name__ == "__main__":
    raise SystemExit(main())
