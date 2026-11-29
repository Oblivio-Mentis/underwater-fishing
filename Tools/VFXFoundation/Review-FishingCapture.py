"""Inspect native capture PTS, extract frames around one real event, and mux wall-clock video."""
import argparse
import bisect
import csv
import json
import math
import statistics
from fractions import Fraction
from pathlib import Path

import av
from PIL import Image, ImageDraw


class Capture:
    def __init__(self, run, role="host"):
        self.run=Path(run)
        self.role=role
        self.folder=self.run/role/"continuous"
        self.file=self.folder/"samples.mp4"
        self.frames=list(csv.DictReader((self.folder/"samples.tsv").open(encoding="utf-8-sig"),delimiter="\t"))
        self.events=list(csv.DictReader((self.run/role/"events.tsv").open(encoding="utf-8-sig"),delimiter="\t"))
        self.times=[float(row["realtime"]) for row in self.frames]
        self.ticks=[int(row["gameFrame"]) for row in self.frames]
        if any(b<=a for a,b in zip(self.times,self.times[1:])) or any(b<=a for a,b in zip(self.ticks,self.ticks[1:])):
            raise ValueError("Duplicate or non-monotonic recorded engine frames")
        report=dict(line.rstrip("\n").split("\t",1) for line in (self.folder/"capture-end.tsv").read_text().splitlines(True))
        if int(report["accepted"])-int(report["readbackErrors"])!=len(self.frames) or report["workerError"].strip():
            raise ValueError(report)
        self.native=report

    def find(self, event, occurrence=0, species=None):
        if event.startswith("plate."):
            if self.role!="host":return None
            label=event.removeprefix("plate.")
            for row in csv.reader((self.run/"results"/"stills.tsv").open(encoding="utf-8-sig"),delimiter="\t"):
                if row[0]==label and (not species or row[4]==species):
                    return dict(event=event,realtime=row[1],species=row[4],behaviour=row[5],hooks=row[6],cargoId=row[7],eye=row[2],direction=row[3])
            return None
        phase=event.removeprefix("state.") if event.startswith("state.") else None
        rows=[e for e in self.events if (e["event"]=="state" and e["behaviour"]==phase if phase else e["event"]==event)
              and (not species or e["species"]==species) and float(e.get("viewDepth") or 1)>0 and int(e["hookSeq"] or 0)>0]
        return rows[occurrence] if len(rows)>occurrence else None

    def nearest(self, t):
        r=min(len(self.times)-1,bisect.bisect_left(self.times,t))
        return r if r==0 or abs(self.times[r]-t)<abs(self.times[r-1]-t) else r-1

    def report(self, start=None, end=None):
        rows=[(i,t) for i,t in enumerate(self.times) if (start is None or t>=start) and (end is None or t<=end)]
        ds=[b[1]-a[1] for a,b in zip(rows,rows[1:])]
        if not ds:raise ValueError("Empty interval between recorded frames")
        return {"frames":len(rows),"start":rows[0][1],"end":rows[-1][1],"duration":round(sum(ds),5),
                "meanFPS":round(len(ds)/sum(ds),3),"medianFPS":round(1/statistics.median(ds),3),
                "p99GapMs":round(sorted(ds)[math.ceil(.99*len(ds))-1]*1000,3),"maxGapMs":round(max(ds)*1000,3),
                "gapsOver50ms":sum(x>.05 for x in ds),"poolDropsInWholeSession":int(self.native["droppedAtPool"])}

    def images(self, indices):
        ids=set(indices);result={}
        with av.open(str(self.file)) as source:
            for index,frame in enumerate(source.decode(video=0)):
                if index in ids:
                    # Game-view screenshots on D3D11 already arrive top first; early recorders flip this a second time.
                    pic=frame.to_image()
                    if self.role=="host":pic=pic.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
                    result[index]=pic
                if len(result)==len(ids):break
        if len(result)!=len(ids):raise ValueError("Compressed frames do not cover the timeline")
        return result

    def series(self,event,output,deltas=(-.12,.085,.40),occurrence=0,species=None):
        marker=self.find(event,occurrence,species)
        if not marker:raise ValueError("No visible registered "+event)
        zero=float(marker['realtime'])
        indices=[self.nearest(zero+t) for t in deltas];pictures=self.images(indices)
        output=Path(output);output.mkdir(parents=True,exist_ok=True)
        signed=[]
        for name,i in zip(("before","peak","after"),indices):
            pictures[i].save(output/(name+".jpg"),quality=95,subsampling=0)
            signed.append({"name":name,"index":i,"gameFrame":self.ticks[i],"realtime":self.times[i],"offset":round(self.times[i]-zero,6)})
        descriptor={"semantic":event,"occurrence":occurrence,"source":self.run.name,"role":self.role,
                    "event":marker,"frames":signed,"interval":self.report(zero-.4,zero+.65)}
        (output/"event.json").write_text(json.dumps(descriptor,indent=2)+"\n",encoding="utf8")
        sheet=Image.new('RGB',(1320,282),'#101820');draw=ImageDraw.Draw(sheet)
        for col,(i,mark) in enumerate(zip(indices,signed)):
            x=col*440;sheet.paste(pictures[i].resize((440,247),Image.Resampling.LANCZOS),(x,0))
            draw.text((x+7,253),f"{mark['name']}  {mark['offset']:+.3f} s   frame {mark['gameFrame']}",fill='white')
        sheet.save(output/'series.jpg',quality=90)
        return descriptor

    def film(self, output, start, end):
        # Encode all and only source frames in the interval. Never sample at a fixed FPS or synthesize duplicates.
        output=Path(output);output.parent.mkdir(exist_ok=True,parents=True)
        selected=[i for i,t in enumerate(self.times) if start<=t<=end]
        if len(selected)<2:raise ValueError("Empty frame interval")
        first,last=selected[0],selected[-1];clock=Fraction(1,60000)
        with av.open(str(self.file)) as inp, av.open(str(output),'w',options={'movflags':'faststart'}) as dst:
            encoder=dst.add_stream('libx264',rate=60);encoder.width=inp.streams.video[0].width;encoder.height=inp.streams.video[0].height;encoder.pix_fmt='yuv420p'
            encoder.time_base=clock;encoder.codec_context.time_base=clock;encoder.codec_context.thread_count=3
            encoder.options={'preset':'veryfast','crf':'18','bf':'0'}
            for i,frame in enumerate(inp.decode(video=0)):
                if i<first:continue
                if i>last:break
                if self.role=="host":
                    frame=av.VideoFrame.from_image(frame.to_image().transpose(Image.Transpose.FLIP_TOP_BOTTOM))
                frame.pts=round((self.times[i]-self.times[first])/float(clock))
                frame.time_base=clock
                for packet in encoder.encode(frame):dst.mux(packet)
            for packet in encoder.encode(None):dst.mux(packet)
        with av.open(str(output)) as check:
            if len(check.streams.video)!=1 or len(check.streams.audio):raise ValueError("Unexpected streams")
            written=[float(f.pts*f.time_base) for f in check.decode(video=0)]
        expected=[self.times[i]-self.times[first] for i in selected]
        if len(written)!=len(expected) or max(abs(x-y) for x,y in zip(written,expected))>.001:raise ValueError("Playback changed native PTS")
        return self.report(self.times[first],self.times[last])


if __name__=='__main__':
    ap=argparse.ArgumentParser();ap.add_argument('run',type=Path);ap.add_argument('--role',default='host');ap.add_argument('--event');ap.add_argument('--species');ap.add_argument('--output',type=Path);ap.add_argument('--film',nargs=2,type=float)
    args=ap.parse_args();take=Capture(args.run,args.role)
    if args.event:print(take.series(args.event,args.output,species=args.species))
    if args.film:print(take.film(args.output,*args.film))
    if not args.film and not args.event:print(take.report())
