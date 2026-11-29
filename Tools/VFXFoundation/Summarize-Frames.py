"""Compare full ordinary game frames from matching LAN development runs."""
import argparse
import csv
import hashlib
import json
import math
import statistics
from pathlib import Path


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def quantiles(seq):
    if not seq:
        return None
    values=sorted(seq)
    return {"median":round(statistics.median(values),4),"p95":round(values[math.ceil(.95*len(values))-1],4),
            "max":round(values[-1],4),"samples":len(values)}


def capture(root):
    found={}
    for result in sorted(root.glob("*/results/fishing.json")):
        status=load(result)
        if status["status"]!="passed":
            continue
        folder=result.parent/"frames"
        for file in folder.glob("*.csv"):
            rows=list(csv.DictReader(file.open(encoding="utf8")))
            section=result.parents[1].name+"/"+file.stem
            if not rows:
                continue
            metrics={}
            for name in ("elapsedMs","cpuMs","gpuMs","pipelineGpuMs","gcAllocatedBytes"):
                threshold=-1 if name=="gcAllocatedBytes" else 0
                metrics[name]=quantiles([float(row[name]) for row in rows if float(row[name])>threshold])
            found[section]={"stats":metrics,"censusBegin":load(file.with_name(file.stem+"-begin.json")),
                            "censusEnd":load(file.with_name(file.stem+"-end.json")),
                            "rawSha256":hashlib.sha256(file.read_bytes()).hexdigest(),
                            "nativeStamps":len(set(row["frameStartTimestamp"] for row in rows if row["frameStartTimestamp"]!="0")),
                            "rawFrames":len(rows),"trial":status["status"]}
    return found


def compare(baseline,candidate):
    result={}
    for section in sorted(set(baseline)&set(candidate)):
        a,b=baseline[section],candidate[section]
        diff={}
        for k,left in a["stats"].items():
            right=b["stats"][k]
            if left and right:
                diff[k]={q:round(right[q]-left[q],4) for q in ("median","p95")}
        result[section]={"before":a,"after":b,"afterMinusBefore":diff}
    return result


if __name__=="__main__":
    parser=argparse.ArgumentParser()
    for n in ("before","after","output"):
        parser.add_argument(n,type=Path)
    args=parser.parse_args()
    before,after=capture(args.before),capture(args.after)
    if set(before)!=set(after):
        raise SystemExit(f"Section mismatch: {sorted(set(before)^set(after))}")
    if not before:
        raise SystemExit("No completed frame samples")
    result={"method":"Full present in the Windows standalone game at native time scale with ordinary input and a separate headless connected owner. No film recorder or screenshot requests during profile windows. FrameTimingManager supplies timing of presented frames. Where Windows/D3D11 reports no hardware GPU present time, pipelineGpuMs is the native asynchronous D3D11 timestamp around the actual ordinary URP frame, including its active camera stack. No second camera is submitted. elapsed is the game wall-frame delta. GC uses ProfilerRecorder/GC Allocated In Frame for the live host process. Renderer/particle/material/mesh/object census runs at each segment boundary outside sample collection. Zero/unavailable hardware times are omitted, including the possibility of all samples unavailable for a metric.","statistics":"Per-segment distribution, median and nearest-rank p95. Positive after-minus-before means slower or more allocated. Effect-heavy segments are dynamic; values describe these runs, not device-independent budgets.","sections":compare(before,after)}
    args.output.parent.mkdir(parents=True,exist_ok=True)
    args.output.write_text(json.dumps(result,indent=2)+"\n",encoding="utf8")
