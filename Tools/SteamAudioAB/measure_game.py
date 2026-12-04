"""Print per-pose measurements from the game's -raid-spatial-trial capture (Python 3 + NumPy)."""
import argparse
import csv
from itertools import groupby
from pathlib import Path
import sys

import numpy as np


def db(power):
    return np.round(10 * np.log10(np.maximum(power, 1e-14)), 2)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture", type=Path, help="directory containing windows.csv and mix.s16le")
    args = parser.parse_args()
    mix = np.memmap(args.capture / "mix.s16le", dtype="<i2", mode="r").reshape(-1, 2)
    writer = csv.writer(sys.stdout, lineterminator="\n")
    writer.writerow(("medium", "path", "pose", "samples", "rmsL_dBFS", "rmsR_dBFS",
                     "rmsStereo_dBFS", "peakL_dBFS", "peakR_dBFS", "quiet5ms",
                     "medianGain", "medianCutoffHz", "spatializer", "deltaUnderruns",
                     "band4_8kL_relative_dB", "band4_8kR_relative_dB"))
    window = np.hanning(960)
    freq = np.fft.rfftfreq(len(window), 1 / 48000)
    band = (freq >= 4000) & (freq < 8000)
    offset = 0
    with (args.capture / "windows.csv").open(newline="", encoding="utf-8-sig") as src:
        for key, group in groupby(csv.DictReader(src), lambda r: (r["medium"], r["path"], r["pose"])):
            rows = list(group)
            start = offset
            for row in rows:
                if int(row["start"]) != offset:
                    raise ValueError(f"Discontinuous sample index in {key}")
                offset += int(row["frames"])
            segment = mix[start:offset].astype(float) / 32768
            if len(segment) != offset - start or len(segment) < len(window):
                raise ValueError(f"Incomplete stereo data in {key}")
            power = segment ** 2
            quiet = power[:len(power) // 240 * 240].reshape(-1, 240, 2).mean(axis=(1, 2)) < 1e-10
            frames = segment[:len(segment) // 960 * 960].reshape(-1, 960, 2)
            spectrum = abs(np.fft.rfft(frames * window[None, :, None], axis=1)) ** 2
            writer.writerow((*key, len(segment), *db(power.mean(axis=0)), db(power.mean()),
                             *db(power.max(axis=0)), quiet.sum(), np.median([float(r["gain"]) for r in rows]),
                             np.median([float(r["cutoff"]) for r in rows]),
                             all(r["spatial"] == "True" for r in rows),
                             int(rows[-1]["underruns"]) - int(rows[0]["underruns"]),
                             *db(spectrum[:, band, :].mean(axis=(0, 1)))))
    if offset != len(mix):
        raise ValueError("Unindexed stereo samples at end of capture")


if __name__ == "__main__":
    main()
