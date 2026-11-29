"""Mux the captured listener and variable-rate game frames using their original wall clock."""
import argparse
import array
import pathlib
import shutil
import subprocess
import sys
import tempfile
import wave

def encode(run, output, ffmpeg):
    rows = [line.split("\t") for line in (run / "frames/timeline.tsv").read_text().splitlines()]
    if len(rows) < 2:
        raise ValueError("Fewer than two recorded frames")
    stamps = [float(t) for _, t in rows]
    frames = [run / "frames" / f"frame-{int(i):05}.jpg" for i, _ in rows]
    if any(not frame.is_file() for frame in frames):
        raise ValueError("A submitted frame failed GPU readback; this recording is incomplete")
    listener = run / "listener.wav"
    with wave.open(str(listener), "rb") as audio:
        length = audio.getnframes() / audio.getframerate()
        peak = 0
        while chunk := audio.readframes(16384):
            values = array.array("h",chunk)
            if sys.byteorder != "little":
                values.byteswap()
            peak = max(peak, max(values), -min(values))
    if not peak:
        raise ValueError("The listener track is silent")
    if abs(length - stamps[-1]) > max(1.25, length * .04):
        raise ValueError(f"Listener duration {length:.3f}s differs from frame clock {stamps[-1]:.3f}s")
    # ffconcat uses relative names from its directory. Numeric frame filenames never need shell escaping.
    with tempfile.NamedTemporaryFile(mode="w",suffix=".ffconcat",dir=run/"frames",encoding="ascii",delete=False) as manifest:
        filename = pathlib.Path(manifest.name)
        manifest.write("ffconcat version 1.0\n")
        for i, frame in enumerate(frames):
            manifest.write(f"file '{frame.name}'\n")
            end = stamps[i+1] if i+1 < len(stamps) else max(stamps[-1]+.04,length)
            manifest.write(f"duration {max(.001,end-(stamps[i] if i else 0)):.6f}\n")
        manifest.write(f"file '{frames[-1].name}'\n")
    try:
        subprocess.run([ffmpeg,"-nostdin","-n","-hide_banner","-loglevel","error","-f","concat","-safe","1","-i",filename,
                        "-i",listener,"-c:v","libx264","-crf","21","-preset","fast","-pix_fmt","yuv420p","-fps_mode","vfr",
                        "-c:a","aac","-b:a","128k","-movflags","+faststart",output],check=True)
    finally:
        filename.unlink(missing_ok=True)
    print(f"{len(frames)} game frames, {length:.2f}s listener output, peak {peak}/32768; {output}")

if __name__ == "__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run",type=pathlib.Path)
    parser.add_argument("output",type=pathlib.Path)
    parser.add_argument("--ffmpeg",default=shutil.which("ffmpeg") or "ffmpeg")
    args=parser.parse_args()
    encode(args.run.resolve(),args.output.resolve(),args.ffmpeg)
