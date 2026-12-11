using UnityEngine;
using UnityEngine.Rendering;

namespace Raid
{
    public sealed partial class DiverMotor
    {
        internal static DiverMotor CrewView(int owner)
        {
            if (owner < 0) return null;
            foreach (var member in ClientCrew) if(member && member.OwnerId==owner && !member.IsDead) return member;
            return null;
        }
    }

    // Each strip is vertical. Both simulation and presentation clip its columns to the
    // first solid below the hand line and omit strips crossed by solid geometry.
    internal sealed class SeinePanel
    {
        internal const int Cells=12;
        readonly Vector3[] top=new Vector3[Cells+1], bottom=new Vector3[Cells+1];
        readonly bool[] open=new bool[Cells];
        static readonly RaycastHit[] hits=new RaycastHit[24];
        internal bool Clear(int cell) => open[cell];
        internal Vector3 Point(int column,float row) => Vector3.Lerp(top[column],bottom[column],row);

        static float Clearance(Vector3 from,Vector3 to)
        {
            Vector3 step=to-from;
            float length=step.magnitude;
            if (length<.001f) return length;
            int n=Physics.RaycastNonAlloc(from,step/length,hits,length,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if (n==hits.Length) return 0;
            float clear=length;
            for (int i=0;i<n;i++)
            {
                var collider=hits[i].collider;
                if (collider.GetComponentInParent<FishActor>() || collider.GetComponentInParent<DiverMotor>()) continue;
                clear=Mathf.Min(clear,Mathf.Max(0,hits[i].distance-.04f));
            }
            return clear;
        }
        internal static bool ClearSegment(Vector3 a,Vector3 b) => Clearance(a,b)+.001f>=Vector3.Distance(a,b);

        internal void Sample(Vector3 left,Vector3 right)
        {
            var settings=ActiveFisheryTuning.Get;
            bool connected=ClearSegment(left,right) && ClearSegment(right,left);
            float slack=1-Mathf.InverseLerp(settings.netMinimumSpan,settings.netComfortMin,Vector3.Distance(left,right));
            for (int i=0;i<=Cells;i++)
            {
                float u=i/(float)Cells;
                var start=Vector3.Lerp(left,right,u);
                float height=Clearance(start,start+Vector3.down*settings.netHeight);
                float sag=Mathf.Min(height,.8f*slack*Mathf.Sin(Mathf.PI*u));
                top[i]=start+Vector3.down*sag;
                bottom[i]=start+Vector3.down*height;
                if (i==0) continue;
                open[i-1]=connected;
                if (!connected) continue;
                for (int row=0;row<=4;row++)
                    if (!ClearSegment(Point(i-1,row*.25f),Point(i,row*.25f))) { open[i-1]=false; break; }
            }
        }

        internal bool Crossed(SeinePanel last,Vector3 from,Vector3 to,float maxWidth)
        {
            float tolerance=ActiveFisheryTuning.Get.netThickness;
            float motion=Vector3.Distance(from,to)+Mathf.Max(Vector3.Distance(top[0],last.top[0]),
                Vector3.Distance(top[Cells],last.top[Cells]));
            if (motion>8f) return false; // Discontinuous poses are not a physical sweep.
            int steps=Mathf.Max(1,Mathf.CeilToInt(motion/(tolerance*.45f)));
            for(int j=0;j<=steps;j++)
            {
                float t=j/(float)steps;
                var p=Vector3.Lerp(from,to,t);
                var a=Vector3.Lerp(last.top[0],top[0],t);
                var b=Vector3.Lerp(last.top[Cells],top[Cells],t);
                var across=Vector3.ProjectOnPlane(b-a,Vector3.up);
                float width=across.magnitude;
                if (width<ActiveFisheryTuning.Get.netMinimumSpan || Vector3.Distance(a,b)>maxWidth) continue;
                float u=Mathf.Clamp01(Vector3.Dot(p-a,across)/(width*width))*Cells;
                int cell=Mathf.Min((int)u,Cells-1);
                if (!open[cell] || !last.open[cell]) continue;
                float f=u-cell;
                var high=Vector3.Lerp(Vector3.Lerp(last.top[cell],last.top[cell+1],f),Vector3.Lerp(top[cell],top[cell+1],f),t);
                var low=Vector3.Lerp(Vector3.Lerp(last.bottom[cell],last.bottom[cell+1],f),Vector3.Lerp(bottom[cell],bottom[cell+1],f),t);
                var contact=new Vector3(high.x,Mathf.Clamp(p.y,low.y,high.y),high.z);
                if ((p-contact).sqrMagnitude>tolerance*tolerance) continue;
                float row=Mathf.InverseLerp(high.y,low.y,contact.y);
                var previousContact=Vector3.Lerp(last.Point(cell,row),last.Point(cell+1,row),f);
                if (ClearSegment(previousContact,contact) && ClearSegment(high,contact) &&
                    ClearSegment(contact,p) && ClearSegment(from,to)) return true;
            }
            return false;
        }
    }

    public sealed class RigFishingLines : MonoBehaviour
    {
        const int Rows=6;
        readonly SeinePanel panel=new();
        readonly LineRenderer[] strands=new LineRenderer[SeinePanel.Cells];
        readonly System.Collections.Generic.List<Transform> catchModels=new();
        static Material cord;
        bool hasSurface;
        float foldAt=-1;
        Color ropeColor;
        public static void Present(GameObject model,TechRig rig)
        {
            if (rig.kind=="cage") { model.GetComponent<TechRigShell>().DisplayCageHandset(rig); return; }
            if (!rig.NetOpen) return;
            var lines=model.GetComponent<RigFishingLines>();
            if (!lines) lines=model.AddComponent<RigFishingLines>();
            var a=DiverMotor.CrewView(rig.operatorId); var b=DiverMotor.CrewView(rig.helperId);
            if (!a || !b) return;
            var left=a.GetComponent<HarpoonTool>().NetAnchor(true);
            var right=b.GetComponent<HarpoonTool>().NetAnchor(true);
            float tension=Mathf.InverseLerp(ActiveFisheryTuning.Get.netComfortMin,
                TechCatalog.Find("net").range,Vector3.Distance(left,right));
            lines.ropeColor=Color.Lerp(new Color(.65f,.82f,.81f),new Color(1f,.075f,.035f),tension);
            lines.panel.Sample(left,right);
            lines.hasSurface=true;
            lines.ShowContents(rig);
            lines.Draw(0);
        }

        void ShowContents(TechRig rig)
        {
            while (rig!=null && catchModels.Count<rig.contents.Count)
            {
                var item=rig.contents[catchModels.Count];
                var body=CatchFishModel.Create(transform,item.species,item.id);
                catchModels.Add(body.transform);
            }
        }

        public void Fold(TechRig rig)
        {
            if (foldAt>=0) return;
            if (!hasSurface) { Destroy(gameObject); return; }
            ShowContents(rig);
            foldAt=Time.time;
            Destroy(gameObject,ActiveFisheryTuning.Get.netFoldSeconds);
        }
        void Update()
        {
            if (foldAt>=0) Draw(Mathf.SmoothStep(0,1,(Time.time-foldAt)/ActiveFisheryTuning.Get.netFoldSeconds));
        }
        void Draw(float fold)
        {
            Vector3 hand=panel.Point(0,0);
            for (int i=0;i<strands.Length;i++)
            {
                if (!strands[i])
                {
                    var go=new GameObject("Плетение");go.transform.SetParent(transform,false);
                    var rope=strands[i]=go.AddComponent<LineRenderer>();
                    if (!cord) cord=new Material(Shader.Find("Sprites/Default"));
                    rope.sharedMaterial=cord;rope.positionCount=Rows*4+3;rope.widthMultiplier=.024f;
                    rope.useWorldSpace=true;rope.shadowCastingMode=ShadowCastingMode.Off;
                }
                var strand=strands[i];
                strand.startColor=strand.endColor=ropeColor;
                strand.enabled=panel.Clear(i);
                if (!strand.enabled) continue;
                int index=0;
                void Put(int column,float row) => strand.SetPosition(index++,Vector3.Lerp(panel.Point(column,row),hand,fold));
                Put(i,0);
                for (int row=0;row<Rows;row++)
                {
                    float top=row/(float)Rows, bottom=(row+1)/(float)Rows;
                    Put(i+1,top); Put(i,bottom); Put(i+1,bottom); Put(i,top);
                }
                Put(i,1); Put(i+1,1);
            }
            for (int j=0;j<catchModels.Count;j++)
            {
                var model=catchModels[j];
                Vector3 at=panel.Point(2+j*3%9,.5f+.09f*(j%5));
                model.position=Vector3.Lerp(at,hand,fold);
                model.localScale=Vector3.one*Mathf.Lerp(.48f,.05f,fold);
            }
        }
    }
}
