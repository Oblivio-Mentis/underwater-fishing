"""Encode real-time owner/peer capture. Input clock comes from the live recorder; output is silent."""
import argparse
import json
import statistics
import subprocess
import tempfile
from pathlib import Path


def encode(movie, output, ffmpeg, begin=0, end=None):
    rows=[]
    for row in (movie / "timeline.tsv").read_text().splitlines():
        idx, time = row.split("\t")
        stamp=float(time)
        if stamp < begin or (end is not None and stamp > end):
            continue
        frame=movie / f"frame-{int(idx):05}.jpg"
        # Clients can be shut down while their last queued GPU readback is still pending.
        if not frame.is_file():
            continue
        rows.append((frame, stamp))
    if len(rows) < 2:
        raise ValueError("The interval contains fewer than two decoded frames")
    deltas=[b[1]-a[1] for a,b in zip(rows,rows[1:])]
    if min(deltas)<=0:
        raise ValueError("Non-monotonic capture timeline")
    output.parent.mkdir(parents=True,exist_ok=True)
    with tempfile.NamedTemporaryFile(mode="w",suffix=".ffconcat",encoding="utf8",delete=False) as temp:
        temp.write("ffconcat version 1.0\n")
        for (path,_),delay in zip(rows,deltas):
            temp.write(f"file '{path.resolve().as_posix()}'\nduration {delay:.7f}\n")
        temp.write(f"file '{rows[-1][0].resolve().as_posix()}'\n")
    try:
        subprocess.run([ffmpeg,"-nostdin","-hide_banner","-loglevel","error","-n","-f","concat","-safe","0","-i",
                        temp.name,"-an","-fps_mode","vfr","-c:v","libx264","-crf","21","-preset","veryfast",
                        "-threads","3","-pix_fmt","yuv420p","-movflags","+faststart",str(output)],check=True)
    finally:
        Path(temp.name).unlink(missing_ok=True)
    return {"frames":len(rows),"durationSeconds":round(sum(deltas),3),"medianSampleFPS":round(1/statistics.median(deltas),2),
            "maxFrameGapSeconds":round(max(deltas),3),"begin":rows[0][1],"end":rows[-1][1]}


if __name__=="__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("movie",type=Path)
    parser.add_argument("output",type=Path)
    parser.add_argument("--ffmpeg",default="ffmpeg")
    parser.add_argument("--begin",type=float,default=0)
    parser.add_argument("--end",type=float)
    args=parser.parse_args()
    print(json.dumps(encode(args.movie,args.output,args.ffmpeg,args.begin,args.end)))

