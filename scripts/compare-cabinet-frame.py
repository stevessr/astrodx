#!/usr/bin/env python3
"""Compare two already aligned, lossless cabinet frames without rescaling."""
import argparse
import json
from pathlib import Path

import numpy as np
from PIL import Image


def compare(reference, candidate, mask=None, diff=None):
    with Image.open(reference) as image:
        expected = np.asarray(image.convert("RGB"), dtype=np.int16)
    with Image.open(candidate) as image:
        actual = np.asarray(image.convert("RGB"), dtype=np.int16)
    if expected.shape != actual.shape:
        raise ValueError("frame dimensions differ; align both captures to the same native pixel grid")

    selected = np.ones(expected.shape[:2], dtype=bool)
    if mask is not None:
        with Image.open(mask) as image:
            selected = np.asarray(image.convert("L")) == 255
        if selected.shape != expected.shape[:2] or not selected.any():
            raise ValueError("mask must match the frame dimensions and contain white pixels")

    error = np.abs(expected - actual)
    pixels = error.max(axis=2)
    if diff is not None:
        heat = np.zeros(expected.shape, dtype=np.uint8)
        heat[:, :, 0] = np.where(selected, np.minimum(pixels * 8, 255), 0)
        Image.fromarray(heat).save(diff)

    return {
        "width": expected.shape[1], "height": expected.shape[0],
        "compared_pixels": int(selected.sum()), "total_pixels": int(selected.size),
        "different_pixels": int(np.count_nonzero(pixels[selected])),
        "mean_absolute_channel_error": float(error[selected].mean()),
        "max_channel_error": int(pixels[selected].max()),
        "masked": mask is not None,
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("reference", type=Path)
    parser.add_argument("candidate", type=Path)
    parser.add_argument("--mask", type=Path, help="255 = compare; exploratory ROI only")
    parser.add_argument("--diff", type=Path, help="optional red error heatmap PNG")
    args = parser.parse_args()
    try:
        report = compare(args.reference, args.candidate, args.mask, args.diff)
    except (OSError, ValueError) as error:
        parser.error(str(error))
    print(json.dumps(report, ensure_ascii=False))
    return int(report["different_pixels"] != 0)


if __name__ == "__main__":
    raise SystemExit(main())
