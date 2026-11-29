using Raid.Vfx;
using UnityEngine;

namespace Raid
{
    public sealed partial class FishActor
    {
        struct BubblePass
        {
            public float start, duration, strength, roll;
            public int step, side;
            public bool active, surge, cruising;
        }

        BubblePass[] bubblePasses;
        float nextFlankPass;
        int passOrdinal;

        void BeginBubblePass(float now, float effort, int side, bool surge, FishingArt.SpeciesWater tuning,bool fighting)
        {
            if (tuning.flankClusterScale<=0 || (!surge && now<nextFlankPass)) return;
            // Two wings can release together. The pass already wraps both sides.
            if (surge && bubblePasses!=null)
                for (int i=0;i<bubblePasses.Length;i++)
                    if (bubblePasses[i].active && bubblePasses[i].surge && now-bubblePasses[i].start<.07f) return;
            bubblePasses??=new BubblePass[3];
            int index=0;
            for (int i=0;i<bubblePasses.Length;i++)
            {
                if (!bubblePasses[i].active) { index=i; break; }
                if (bubblePasses[i].start<bubblePasses[index].start) index=i;
            }
            ++passOrdinal;
            bubblePasses[index]=new BubblePass
            {
                active=true, start=now, duration=tuning.flankTransit*(surge?1.12f:.91f),
                strength=effort, side=side==0 ? ((passOrdinal&1)==0?1:-1) : side,
                cruising=!fighting, roll=Mathf.Sin(passOrdinal*2.39f)*.37f, surge=surge
            };
            nextFlankPass=now+(fighting?Mathf.Max(.21f,tuning.strokeInterval*.95f):Mathf.Lerp(1.62f,.76f,effort));
        }

        void PresentBubblePasses(float now,FishingArt.Look look,FishingArt.SpeciesWater settings)
        {
            if (bubblePasses==null || !fxSkin) return;
            for (int i=0;i<bubblePasses.Length;i++)
            {
                ref var pass=ref bubblePasses[i];
                if (!pass.active) continue;
                float age=(now-pass.start)/Mathf.Max(.1f,pass.duration);
                int steps=pass.surge?5:3;
                // Late frames resume at the travelled distance without replaying an entire trail at once.
                int stage=Mathf.Min(steps-1,Mathf.FloorToInt(age*steps));
                if (age>1.28f) { pass.active=false; continue; }
                if (stage<pass.step) continue;
                pass.step=stage+1;
                float along=(float)stage/(steps-1);
                int primary=pass.side;
                float size=settings.flankClusterScale*look.bubbleSize*Mathf.Sqrt(look.bubbleDensity);
                if (pass.cruising) size*=Mathf.Lerp(.30f,.62f,pass.strength);
                float angle=pass.roll + Mathf.Lerp(-.30f,1.54f,along) + .14f*Mathf.Sin(along*4.8f);
                // An uneven mass rolls up one flank, crests the dorsal ridge and sheds at the tail.
                // A thinner, delayed band on the opposite side leaves gaps revealing the skin.
                PlaceFlankCluster(ref pass,along,angle,primary,size,look,false);
                if (pass.surge || !pass.cruising && stage!=1)
                    PlaceFlankCluster(ref pass,Mathf.Clamp01(along+.15f),.59f-angle*.58f,-primary,size*.76f,look,false);
                // Adjacent pockets overlap into a broken collar, particularly along the loaded flank.
                // Their different heights and sizes keep the bank from becoming a uniform tube.
                if (!pass.cruising && stage<steps-1)
                    PlaceFlankCluster(ref pass,Mathf.Clamp01(along+.105f),angle-.73f,primary,size*.82f,look,false);
                if (pass.surge && stage is 1 or 3)
                    PlaceFlankCluster(ref pass,Mathf.Clamp01(along-.095f),angle-.69f,-primary,size*.81f,look,false);
                if (stage==steps-1)
                {
                    PlaceFlankCluster(ref pass,1,angle,primary,size*1.13f,look,true);
                    pass.active=false;
                }
            }
        }

        void PlaceFlankCluster(ref BubblePass pass,float along,float angle,int side,float size,
            FishingArt.Look look,bool shed)
        {
            if (side<0) angle=Mathf.PI-angle;
            var body=fxSkin.transform;
            Vector3 position=fxSkin.RearSurface(along,angle,.047f+.022f*along);
            Vector3 axis=(body.right*(side*.34f)+body.up*(.12f+.25f*along)-body.forward*(.87f+along*.40f)).normalized;
            if (shed && fxSkin.Tail)
            {
                var fin=fxSkin.Tail;
                position=Vector3.Lerp(position,fin.TransformPoint(0,.01f,-.27f),.82f);
                axis=(axis+fin.TransformDirection(Vector3.back)*.53f).normalized;
            }
            float modelScale=(body.TransformVector(Vector3.right).magnitude+body.TransformVector(Vector3.up).magnitude)*.5f;
            float patchSize=size*Mathf.Clamp(modelScale,.55f,2.6f)*(pass.surge?1.04f:.90f);
            // Keep the bubbles with the turning flank initially. The shared world-space pool
            // applies drag, upward drift and separation while the animal moves away.
            Vector3 entrained=waterVelocity*(shed?.58f:1.24f)+axis*(shed?.68f:.19f);
            var style=new FishingWaterStyle {count=1,priority=pass.surge,lifetime=look.duration*(shed?1.22f:.99f),
                contrast=look.contrast,speed=look.travelSpeed};
            int born=WaterFx.EmitLive(WaterFxKind.FlankBubbleCluster,position,axis,1f,entrained,patchSize,0,false,style);
            if (shed && pass.surge)
            {
                // Aerated return flow leaves at the moving fin, bends with the stroke and lingers in world space.
                Vector3 aft = (-body.forward + body.right * (side * .36f) + body.up * .13f).normalized;
                float width = modelScale * look.wakeWidth * .33f;
                FishingWake.Emit(position, aft, body.right * side, width, width * 3.4f * look.wakeLength,
                    look.deflection * .55f, look.duration * .86f, true, look.wakeForm, look.travelSpeed,
                    look.currentVisibility * Mathf.Lerp(.58f, 1f, Mathf.Clamp01(pass.strength)));
            }
            FishingArt.MarkCluster(this,shed?"tail-shed":side<0?"port-flank":"starboard-flank",position,born);
        }
    }
}
