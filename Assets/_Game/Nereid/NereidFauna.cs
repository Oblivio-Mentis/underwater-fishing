using System.Collections.Generic;
using UnityEngine;

namespace Raid.Nereid
{
    public sealed class NereidFauna : MonoBehaviour
    {
        static readonly Color Pale=new(.66f,.66f,.46f),Dark=new(.061f,.104f,.137f);
        readonly List<Object> owned=new();
        Material skin,luminous;
        Transform eel,eelPhotophores;
        FlexibleBody eelBody;
        TripoSwimRig eelRig;
        Vector3[] eelPath;
        bool firstEel=true;
        float nextEelStroke;

        Material Material(string shader,string name)
        {
            var material=new Material(Resources.Load<Shader>(shader)){name=name};owned.Add(material);return material;
        }

        Transform Node(Transform parent,string name,Vector3 offset)
        {
            var node=new GameObject(name).transform;node.SetParent(parent,false);node.localPosition=offset;return node;
        }
        Transform Part(Transform parent,string name,ReefGeometry geometry,Material material)
        {
            var piece=Node(parent,name,Vector3.zero);
            var mesh=geometry.Mesh(name);owned.Add(mesh);
            piece.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            piece.gameObject.AddComponent<MeshRenderer>().sharedMaterial=material;
            return piece;
        }

        void MakeEel()
        {
            eel=Node(transform,"Сетевик",Vector3.zero);
            var prefab=TripoSwimRig.Prefab("NetEel");
            if (prefab)
            {
                eelRig=Instantiate(prefab,eel,false).GetComponent<TripoSwimRig>();
                eelPath=new Vector3[22];
                return;
            }
            eelBody=new FlexibleBody(this,eel,"Ribbon body",22,.29f,Dark,skin);
            eelPath=eelBody.Path;
            var face=new ReefGeometry();
            face.Tube(new[]{new Vector3(0,0,-.15f),new(0,.02f,.14f),new(0,-.035f,.59f)},new[]{.27f,.33f,.09f},Dark,11,.8f);
            for(int s=-1;s<=1;s+=2)
            {
                face.Tube(new[]{new Vector3(s*.19f,-.02f,.22f),new(s*.16f,-.15f,.53f),new(s*.09f,-.12f,.72f)},new[]{.104f,.068f,.018f},Pale,7);
                face.Tube(new[]{new Vector3(s*.2f,.06f,.3f),new(s*.24f,.06f,.41f)},new[]{.076f,.038f},new Color(.81f,.43f,.12f),7);
            }
            Part(eel,"Scraping jaws",face,skin);
            var eyes = new ReefGeometry();
            for (int i = -1; i <= 1; i += 2)
                for (int j = 0; j < 3; j++)
                {
                    var point = new Vector3(i * (.17f + j * .03f),.11f,.38f - j * .17f);
                    eyes.Tube(new[]{point,point + Vector3.up * .028f},new[]{.035f - j * .006f,.006f},new Color(.9f,.37f,.1f),6);
                }
            eelPhotophores = Part(eel,"Hunting photophores",eyes,luminous);
        }

        internal void BuildEelOnly(ThreatTuning tuning)
        {
            skin=Material("NereidReef","Night eel skin");
            luminous=Material("NereidReef","Night eel photophores");
            skin.SetFloat("_Hide",1);luminous.SetFloat("_Glow",1.35f);
            MakeEel();eel.localScale=Vector3.one*tuning.eelScale;
        }
        internal void PresentEelOnly(ThreatDirector.ReefSnapshot state)
        {
            float t=Time.time;
            float blend=firstEel || !eel.gameObject.activeSelf || (eel.position-state.Eel).sqrMagnitude>144f
                ?1:1-Mathf.Exp(-Time.deltaTime*9);
            eel.gameObject.SetActive(state.HasEel);
            if(state.HasEel)
            {
                Vector3 previous=eel.position;
                eel.position=Vector3.Lerp(eel.position,state.Eel,blend);
                RaidWorld.Instance?.Sounds?.Loop(state.EelPhase == 2 ? WorldSound.EelLunge : WorldSound.EelSwim, eel, 1f);
                if(state.EelHeading.sqrMagnitude>.1f)eel.rotation=Quaternion.Slerp(eel.rotation,Quaternion.LookRotation(state.EelHeading),blend);
                for(int i=0;i<eelPath.Length;i++)
                {
                    float u=i/(float)(eelPath.Length-1);
                    eelPath[i]=new Vector3(Mathf.Sin(u*6.4f-t*(state.EelPhase==2?7.6f:3.7f))*.52f*u,Mathf.Sin(u*4-t*1.4f)*u*.24f,-3.7f*u);
                }
                if(eelRig)eelRig.PoseEel(eelPath);
                else eelBody.Deform();
                var delta=eel.position-previous;
                if (blend<1 && t>=nextEelStroke && delta.sqrMagnitude>.00001f && Time.deltaTime>.0001f)
                {
                    bool lunging=state.EelPhase==2;
                    float phase=t*(lunging?7.6f:3.7f);
                    nextEelStroke=t+Mathf.PI/(lunging?7.6f:3.7f);
                    var tip=eel.TransformPoint(eelPath[eelPath.Length-1]);
                    var flow=(-eel.forward-eel.right*(.62f*Mathf.Cos(6.4f-phase))).normalized;
                    if(lunging)
                    {
                        var shoulder=eel.TransformPoint(eelPath[eelPath.Length*2/3]+Vector3.up*.10f);
                        var look=Raid.Vfx.FishingArt.Active;
                        Raid.Vfx.WaterFx.Emit(Raid.Vfx.WaterFxKind.FlankBubbleCluster,shoulder,flow,.68f,
                            delta/Time.deltaTime*.72f,eel.lossyScale.x*.61f,fishing:look.Air(1,false,.76f));
                    }
                    Raid.Vfx.FishingWake.SwimPulse(tip,flow,eel.right,delta/Time.deltaTime,
                        eel.lossyScale.x*(lunging?.38f:.25f),lunging?.92f:.46f);
                }
                if (eelPhotophores) eelPhotophores.localScale = Vector3.one * (state.EelPhase == 1 ? 1 + .12f * Mathf.Sin(t*14) : 1);
            }
            firstEel=false;
        }

        sealed class FlexibleBody
        {
            const int Sides=10;
            readonly Vector3[] vertices,normals;
            readonly Mesh mesh;
            readonly float width;
            public readonly Vector3[] Path;
            public int Count=>Path.Length;

            public FlexibleBody(NereidFauna owner,Transform parent,string label,int rings,float radius,Color tint,Material material)
            {
                width=radius;Path=new Vector3[rings];vertices=new Vector3[rings*Sides];normals=new Vector3[vertices.Length];
                var colours=new Color[vertices.Length];var faces=new List<int>();
                for(int i=0;i<rings;i++)for(int j=0;j<Sides;j++)
                {
                    int a=i*Sides+j,b=i*Sides+(j+1)%Sides;
                    colours[a]=j<=2&&i%3==0?Color.Lerp(tint,Pale,.45f):tint;
                    if(i==0)continue;
                    faces.Add(a-Sides);faces.Add(b-Sides);faces.Add(b);faces.Add(a-Sides);faces.Add(b);faces.Add(a);
                }
                mesh=new Mesh{name=label};mesh.MarkDynamic();mesh.vertices=vertices;mesh.colors=colours;mesh.SetTriangles(faces,0);
                owner.owned.Add(mesh);
                var node=owner.Node(parent,label,Vector3.zero);node.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
                node.gameObject.AddComponent<MeshRenderer>().sharedMaterial=material;
            }

            public void Deform()
            {
                Vector3 side=Vector3.right;
                for(int i=0;i<Path.Length;i++)
                {
                    float u=i/(float)(Path.Length-1);
                    var tangent=(Path[Mathf.Min(i+1,Path.Length-1)]-Path[Mathf.Max(0,i-1)]).normalized;
                    side=Vector3.ProjectOnPlane(side,tangent);
                    if(side.sqrMagnitude<.001f)side=Vector3.Cross(tangent,Vector3.up);
                    side.Normalize();var up=Vector3.Cross(tangent,side);
                    float rad=width*(1-Mathf.Pow(u,1.3f))+.012f;
                    for(int j=0;j<Sides;j++)
                    {
                        float angle=j*(2*Mathf.PI/Sides);
                        var n=side*Mathf.Cos(angle)+up*Mathf.Sin(angle);
                        vertices[i*Sides+j]=Path[i]+n*rad;normals[i*Sides+j]=n;
                    }
                }
                mesh.vertices=vertices;mesh.normals=normals;mesh.RecalculateBounds();
            }
        }

        void OnDestroy()
        {
            foreach(var asset in owned)if(asset!=null)Destroy(asset);
        }
    }
}
