using UnityEngine;

namespace Raid
{
    public sealed partial class CatchFishModel
    {
        enum StrokeType { Needle, Lantern, Bristle, Sail }
        StrokeType strokeType;
        const int SpineSteps=12;
        readonly Vector3[] strokeCentre=new Vector3[SpineSteps+1], strokeRight=new Vector3[SpineSteps+1],strokeUp=new Vector3[SpineSteps+1];
        float strokeBlend, shoulderArc, caudalArc, archLift, torsion, leftBlade, rightBlade, caudalFlick;
        float barbAt=-1,barbSide,barbVertical,barbGain;

        // Called only when the visible bolt reaches its actual skin contact. The network phase and
        // its clock continue running; a second hook on another side can redirect the shoulder.
        public void ReactToBarb(Vector3 worldNormal)
        {
            if(dead || worldNormal.sqrMagnitude<.0001f)return;
            var local=transform.InverseTransformDirection(worldNormal.normalized);
            float now=Time.time;
            if(now-barbAt<.045f && Mathf.Abs(local.x-barbSide)<.22f)return;
            barbAt=now;
            barbSide=Mathf.Abs(local.x)>.12f?-local.x:Mathf.Sign(local.z)*.48f;
            barbVertical=-local.y;
            barbGain=currentPhase==FishBehaviour.HookShock?.60f:1;
        }

        struct Stroke
        {
            public float shoulder,tail,lift,twist,left,right,flick;
        }

        // A stroke rises smoothly, can be held in compression, releases across neutral,
        // then settles. All times are presentation times, measured from the real game phase.
        static float Rise(float t,float a,float b) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
        static float Accent(float t,float start,float peak,float release) => Rise(t,start,peak)*(1-Rise(t,peak,release));

        static float LateralPhrase(StrokeType type,float t)
        {
            switch(type)
            {
                case StrokeType.Needle:
                    return Accent(t,0,.15f,.25f)-.97f*Accent(t,.18f,.30f,.41f)+
                        .88f*Accent(t,.34f,.45f,.56f)-.49f*Accent(t,.50f,.59f,.77f);
                case StrokeType.Bristle:
                    return Rise(t,0,.30f)*(1-Rise(t,.48f,.64f))-.91f*Accent(t,.52f,.67f,.91f);
                case StrokeType.Lantern:
                    return .89f*Accent(t,.01f,.19f,.44f)-Accent(t,.35f,.52f,.72f)+.31f*Accent(t,.70f,.80f,.94f);
                default:
                    return Accent(t,0,.26f,.53f)-.8f*Accent(t,.43f,.69f,.97f);
            }
        }

        void ScoreStroke(FishBehaviour state,float age,float seed,float tension,float blend,bool passive)
        {
            bool resisting=state is FishBehaviour.HookShock or FishBehaviour.Lateral or FishBehaviour.SurgeWindup or
                FishBehaviour.Surge or FishBehaviour.Weakened or FishBehaviour.LastEscape or FishBehaviour.Carried;
            float poseScale=Raid.Vfx.FishingArt.Active.poseScale;
            float barbAge=Application.isPlaying && barbAt>=0?Time.time-barbAt:1;
            float contact=passive?0:barbGain*Accent(barbAge,-.012f,.044f,.19f);
            float gain=(resisting || contact>.001f) && !passive?poseScale:0;
            strokeBlend=Mathf.Lerp(strokeBlend,gain>0?1:0,blend);
            if(strokeBlend<.002f && gain==0)return;

            float period=presentation?presentation.strokePhraseSeconds:1.16f;
            float cycle=Mathf.Floor(age/period), t=Mathf.Repeat(age,period)/period;
            float side=Mathf.Cos(seed+cycle*Mathf.PI)>=0?1:-1;
            if(state!=FishBehaviour.Lateral && state!=FishBehaviour.Carried)side=Mathf.Cos(seed)>=0?1:-1;
            float phrase=LateralPhrase(strokeType,t);
            float flex, kick, delayed;
            switch(state)
            {
                case FishBehaviour.HookShock:
                    flex=Accent(age,-.04f,.065f,.22f)-.49f*Accent(age,.15f,.25f,.43f);
                    kick=Accent(age,.07f,.15f,.35f); delayed=Accent(age,.055f,.17f,.35f);break;
                case FishBehaviour.SurgeWindup:
                    flex=.19f+.81f*Rise(age,0,.34f);kick=0;delayed=Rise(age,.045f,.40f);break;
                case FishBehaviour.Surge:
                    flex=(1-Rise(age,0,.20f))-.94f*Accent(age,.08f,.24f,.52f);
                    kick=Accent(age,.035f,.18f,.46f);delayed=1-2*Rise(age,.09f,.30f);delayed*=1-Rise(age,.31f,.65f);break;
                case FishBehaviour.LastEscape:
                    flex=Accent(age,0,.09f,.24f)-Accent(age,.16f,.31f,.53f);kick=Accent(age,.13f,.23f,.39f);
                    delayed=.9f*Accent(age,.04f,.17f,.30f)-.85f*Accent(age,.21f,.35f,.57f);break;
                case FishBehaviour.Weakened:
                    flex=.30f*Accent(t,.58f,.75f,.94f);kick=.10f*Accent(t,.73f,.82f,.97f);delayed=flex;break;
                case FishBehaviour.Carried:
                    flex=.77f*phrase;delayed=.82f*LateralPhrase(strokeType,Mathf.Max(0,t-.065f));kick=.55f*Accent(t,.42f,.54f,.71f);break;
                default:
                    flex=phrase;delayed=LateralPhrase(strokeType,Mathf.Max(0,t-.070f));
                    kick=Accent(t,.42f,.55f,.77f);break;
            }
            float clampShoulder=1-.20f*Mathf.Clamp01(tension);
            var s=new Stroke();
            switch(strokeType)
            {
                case StrokeType.Needle:
                    // Give the long snout a restrained counter-thrust. The rear third flips twice past the spine.
                    s.shoulder=-19*flex*side; s.tail=(104*delayed-15*flex)*side;
                    s.lift=-12*flex+8*kick; s.twist=(-12*flex+7*kick)*side;
                    s.flick=27*(delayed-flex)*side;break;
                case StrokeType.Lantern:
                    // A pectoral cups the water while its partner folds; the shoulder follows before the tail.
                    s.shoulder=29*flex*side; s.tail=(76*delayed-14*kick)*side;
                    s.left=.74f*flex*side+.27f*kick; s.right=-.91f*flex*side+.20f*delayed;
                    s.lift=13*delayed-6*kick; s.twist=(21*flex-6*kick)*side;
                    s.flick=16*(delayed-flex)*side;break;
                case StrokeType.Bristle:
                    // Nose and caudal wrist fold into a broad C, hold its weight, then unroll in order.
                    s.shoulder=34*flex*side; s.tail=95*delayed*side;
                    s.lift=(-19*flex+15*kick);s.twist=(27*flex-8*kick)*side;
                    s.left=.33f*flex+.20f*kick; s.right=.27f*flex-.15f*kick;
                    s.flick=21*(delayed-flex)*side;break;
                default:
                    // Opposite strokes cross the disc with a delay; the torso banks between the two crests.
                    s.shoulder=-8*flex*side; s.tail=31*delayed*side; s.lift=9*flex;
                    s.left=flex*side+.48f*kick; s.right=-delayed*side+.30f*kick;
                    s.twist=(21*flex-9*delayed)*side; s.flick=12*(delayed-flex)*side;break;
            }
            if(!resisting)s=default;
            float recoil=contact*(presentation?presentation.hitResponse:1);
            s.shoulder+=barbSide*recoil*12;
            s.tail-=barbSide*recoil*(strokeType==StrokeType.Needle?31:22);
            s.twist+=barbSide*recoil*9;
            s.lift+=barbVertical*recoil*12;
            float curvature=presentation?presentation.fightCurvature:1;
            float banking=presentation?presentation.banking:1;
            shoulderArc=Mathf.Lerp(shoulderArc,s.shoulder*gain*curvature*clampShoulder,blend);
            caudalArc=Mathf.Lerp(caudalArc,s.tail*gain*curvature,blend);
            archLift=Mathf.Lerp(archLift,s.lift*gain,blend);
            torsion=Mathf.Lerp(torsion,s.twist*gain*banking,blend);
            float fins=presentation?presentation.strokeBladeLift:1;
            leftBlade=Mathf.Lerp(leftBlade,s.left*gain*fins,blend);
            rightBlade=Mathf.Lerp(rightBlade,s.right*gain*fins,blend);
            caudalFlick=Mathf.Lerp(caudalFlick,s.flick*gain,blend);
            BuildStrokeSpine();
        }

        void BuildStrokeSpine()
        {
            var centre=Vector3.forward*HeadZ;
            float length=(HeadZ-TailZ)/SpineSteps;
            Vector3 previousHeading=Vector3.forward;
            for(int i=0;i<=SpineSteps;i++)
            {
                float u=i/(float)SpineSteps;
                float anterior=Mathf.Sin(Mathf.PI*u);
                float rear=u*u*(3-2*u);
                var rotation=Quaternion.Euler(archLift*(.20f+u*.80f),
                    shoulderArc*anterior+caudalArc*rear, torsion*(.75f-.60f*u));
                var heading=rotation*Vector3.forward;
                if(i!=0)centre-=(heading+previousHeading).normalized*length;
                strokeCentre[i]=centre;strokeRight[i]=rotation*Vector3.right;strokeUp[i]=rotation*Vector3.up;
                previousHeading=heading;
            }
        }

        Vector3 StrokePosition(Vector3 rest,Vector3 free,float u)
        {
            if(strokeBlend<.002f)return free;
            float index=u*SpineSteps;
            int i=Mathf.Min((int)index,SpineSteps-1);
            float k=index-i;
            var centre=Vector3.LerpUnclamped(strokeCentre[i],strokeCentre[i+1],k);
            var right=Vector3.LerpUnclamped(strokeRight[i],strokeRight[i+1],k);
            var up=Vector3.LerpUnclamped(strokeUp[i],strokeUp[i+1],k);
            float x=rest.x,y=rest.y,z=0;
            float blade=x<0?leftBlade:rightBlade;
            if(ray)
            {
                float span=Mathf.InverseLerp(.14f,.91f,Mathf.Abs(x));
                float fold=blade*Mathf.SmoothStep(0,1,span)*Mathf.Lerp(.48f,.86f,u);
                y+=fold*span;
                x*=1-Mathf.Min(.35f,Mathf.Abs(fold)*.38f);
                z-=fold*.15f;
            }
            else if(strokeType==StrokeType.Lantern || strokeType==StrokeType.Bristle)
            {
                float hinge=strokeType==StrokeType.Lantern?.20f:.25f;
                float arm=Mathf.InverseLerp(hinge,hinge+.17f,Mathf.Abs(x))*Mathf.InverseLerp(.015f,-.09f,y);
                y+=blade*arm*.235f;z+=blade*arm*.12f;
            }
            // Keep some underlying breath and scale glide, while preserving the authored length of the loaded spine.
            var residual=(free-rest)*.22f;
            float axial=rest.z-Mathf.Lerp(HeadZ,TailZ,u);
            var local=centre+right*(x+residual.x)+up*(y+residual.y)+Vector3.Cross(right,up)*(z+axial+residual.z);
            return Vector3.LerpUnclamped(free,local,strokeBlend);
        }
    }
}