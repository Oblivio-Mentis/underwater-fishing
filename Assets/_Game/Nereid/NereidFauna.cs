using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Raid.Nereid
{
    public sealed class NereidFauna : MonoBehaviour
    {
        static readonly Color Armour=new(.19f,.25f,.229f),Soft=new(.152f,.079f,.119f),Pale=new(.66f,.66f,.46f),Dark=new(.061f,.104f,.137f);
        readonly List<Object> owned=new();
        ThreatTuning tuning;
        Material skin,luminous,mud;
        Transform clamRoot,eel,kraken,warning,shadow;
        Transform krakenMantle,eelPhotophores;
        FlexibleBody eelBody,strikingArm;
        TripoSwimRig eelRig;
        Vector3[] eelPath;
        ParticleSystem silt;
        byte previousKraken;
        bool first;
        bool firstEel=true;
        float nextEelStroke;

        public void Build(ThreatTuning tuning)
        {
            this.tuning=tuning;
            skin=Material("NereidReef","Reef fauna");luminous=Material("NereidReef","Photophores");
            skin.SetFloat("_Hide",1);luminous.SetFloat("_Glow",1.35f);
            mud=Material("NereidSilt","Silt bloom");
            MakeKraken();
            kraken.localScale=Vector3.one*tuning.krakenScale;
            // The warned strike area stays centred on the server snapshot.
            shadow.localScale=warning.localScale=Vector3.one/tuning.krakenScale;
            first=true;
        }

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

        // The bottom trap is an open bud: a fleshy base disc and a ring of petals that hinge shut.
        Transform[] petals;
        const int PetalCount=7;
        void MakeClam()
        {
            var bud=Node(transform,"Донный капкан",ThreatDirector.ClamBed);
            bud.rotation=Quaternion.Euler(0,-28,0);
            var seat=new ReefGeometry();
            // Soft base disc with a darker throat where the petals meet.
            const int rim=18;
            int centre=seat.Add(new Vector3(0,.08f,0),Soft*.6f);
            int[] ring=new int[rim];
            for(int i=0;i<rim;i++)
            {
                float a=i*Mathf.PI*2/rim;
                ring[i]=seat.Add(new Vector3(Mathf.Cos(a)*1.25f,.02f+Mathf.Sin(a*3)*.04f,Mathf.Sin(a)*1.25f),Color.Lerp(Soft,Armour,.55f));
            }
            for(int i=0;i<rim;i++)seat.Face(centre,ring[(i+1)%rim],ring[i]);
            // Root tendrils spread into the sand so the bud reads as grown in place.
            for(int i=0;i<5;i++)
            {
                float a=i*1.26f+.4f;
                var d=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                seat.Tube(new[]{d*1.05f,d*1.7f+Vector3.down*.05f,d*2.3f+Vector3.down*.1f},new[]{.12f,.07f,.015f},Armour*.8f,6);
            }
            Part(bud,"Fleshy base",seat,skin);
            petals=new Transform[PetalCount];
            for(int i=0;i<PetalCount;i++)
            {
                float a=i*Mathf.PI*2/PetalCount;
                var hinge=Node(bud,"Petal hinge "+i,new Vector3(Mathf.Cos(a)*1.12f,.06f,Mathf.Sin(a)*1.12f));
                hinge.localRotation=Quaternion.Euler(0,-a*Mathf.Rad2Deg+90,0);
                var petal=new ReefGeometry();
                // Petal in hinge space: +Z points outward, so it closes by rotating about local X toward the centre.
                const int rows=5,cols=5;
                int[,] grid=new int[rows,cols];
                for(int r=0;r<rows;r++)for(int c=0;c<cols;c++)
                {
                    float v=r/(rows-1f),u=c/(cols-1f)-.5f;
                    float width=Mathf.Sin(Mathf.Lerp(.25f,1,v)*Mathf.PI)*.62f+.08f;
                    var point=new Vector3(u*width*2,v*.3f+Mathf.Sin(v*Mathf.PI)*.18f,-v*1.35f);
                    var colour=Color.Lerp(Soft,Pale,v*.75f);
                    if(c%2==0)colour=Color.Lerp(colour,Armour,.25f);
                    grid[r,c]=petal.Add(point,colour);
                }
                for(int r=0;r<rows-1;r++)for(int c=0;c<cols-1;c++)
                {
                    petal.Quad(grid[r,c],grid[r,c+1],grid[r+1,c+1],grid[r+1,c]);
                    petal.Quad(grid[r,c],grid[r+1,c],grid[r+1,c+1],grid[r,c+1]);
                }
                // Pale sensory hairs along the inner rim trigger the snap.
                for(int h=0;h<3;h++)
                {
                    var root=new Vector3((h-1)*.3f,.42f,-1.1f);
                    petal.Tube(new[]{root,root+new Vector3(0,.16f,.07f)},new[]{.025f,.004f},Pale,5);
                }
                petals[i]=Part(hinge,"Petal",petal,skin);
            }
            clamRoot=bud;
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

        void MakeKraken()
        {
            kraken=Node(transform,"Кракен",ThreatDirector.Rift);
            var body=new ReefGeometry();
            body.Tube(new[]{new Vector3(0,-1.5f,1.1f),new(.1f,.4f,.6f),new(.1f,2.65f,-.6f),new(0,3.35f,-1.1f)},
                new[]{1.15f,2.28f,1.18f,.08f},new Color(.148f,.105f,.18f),14,.89f);
            for(int i=0;i<7;i++)
            {
                float a=i*2*Mathf.PI/7;
                Vector3 d=new(Mathf.Cos(a),0,Mathf.Sin(a)),side=Vector3.Cross(d,Vector3.up);
                body.Tube(new[]{d*1.3f,d*2.8f+Vector3.down*.76f,d*4.4f+side*.8f+Vector3.down*1.5f,d*5.7f+side*.93f+Vector3.down*.9f,d*6.3f+side*.48f+Vector3.down*.45f},
                    new[]{.64f,.49f,.31f,.16f,.018f},new Color(.16f,.116f,.21f),10,.85f);
            }
            krakenMantle = Node(kraken,"Kraken mantle",Vector3.zero);
            Part(krakenMantle,"Mantle over the rift",body,skin);
            var eyes=new ReefGeometry();
            for(int s=-1;s<=1;s+=2)
                eyes.Tube(new[]{new Vector3(s*1.1f,.3f,-1.14f),new(s*1.33f,.39f,-1.42f),new(s*1.52f,.46f,-1.5f)},new[]{.04f,.19f,.03f},new Color(.86f,.28f,.055f),9,.5f);
            Part(krakenMantle,"Rift eyes",eyes,luminous);
            strikingArm=new FlexibleBody(this,kraken,"Sweeping arm",25,.71f,new Color(.21f,.15f,.24f),skin);

            warning=Node(kraken,"Rising silt",Vector3.zero);
            silt=warning.gameObject.AddComponent<ParticleSystem>();
            silt.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=silt.main;main.playOnAwake=false;main.loop=true;main.startColor=new ParticleSystem.MinMaxGradient(new Color(.27f,.31f,.23f,.66f),new Color(.49f,.45f,.31f,.39f));
            main.startLifetime=new ParticleSystem.MinMaxCurve(1.1f,1.8f);main.startSpeed=new ParticleSystem.MinMaxCurve(.45f,1.4f);main.startSize=new ParticleSystem.MinMaxCurve(.65f,1.5f);main.maxParticles=75;main.simulationSpace=ParticleSystemSimulationSpace.World;
            var emission=silt.emission;emission.rateOverTime=30;
            var shape=silt.shape;shape.shapeType=ParticleSystemShapeType.Cone;shape.radius=2.25f;shape.angle=19;shape.rotation=new Vector3(-90,0,0);
            var col=silt.colorOverLifetime;col.enabled=true;
            var gradient=new Gradient();gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(.85f,.2f),new GradientAlphaKey(0,1)});col.color=gradient;
            silt.GetComponent<ParticleSystemRenderer>().sharedMaterial=mud;
            shadow=Node(kraken,"Sweep shadow",Vector3.zero);
            var patch=new Mesh{name="Rift shadow"};
            patch.vertices=new[]{new Vector3(-3.7f,0,-3.7f),new(3.7f,0,-3.7f),new(3.7f,0,3.7f),new(-3.7f,0,3.7f)};
            patch.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};
            var ink=new Color(.018f,.035f,.042f,.85f);patch.colors=new[]{ink,ink,ink,ink};
            patch.triangles=new[]{0,2,1,0,3,2};patch.RecalculateBounds();owned.Add(patch);
            shadow.gameObject.AddComponent<MeshFilter>().sharedMesh=patch;
            var shade=shadow.gameObject.AddComponent<MeshRenderer>();shade.sharedMaterial=mud;shade.shadowCastingMode=ShadowCastingMode.Off;
            shadow.gameObject.SetActive(false);
        }

        internal void BuildEelOnly(ThreatTuning tuning)
        {
            skin=Material("NereidReef","Night eel skin");
            luminous=Material("NereidReef","Night eel photophores");
            skin.SetFloat("_Hide",1);luminous.SetFloat("_Glow",1.35f);
            MakeEel();eel.localScale=Vector3.one*tuning.eelScale;first=true;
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

        public void Present(ThreatDirector.ReefSnapshot state)
        {
            float t=Time.time,blend=first||!kraken.gameObject.activeSelf?1:1-Mathf.Exp(-Time.deltaTime*9);
            if(state.HasClam && !clamRoot)
            {
                MakeClam();
                clamRoot.localScale=Vector3.one*tuning.clamScale;
            }
            if(clamRoot)
            {
                clamRoot.gameObject.SetActive(state.HasClam);
                clamRoot.position=state.Clam;
            }
            kraken.position = state.Kraken;
            // Open bud: petals lie back near the sand and breathe. Closed: they fold up over the centre.
            if(state.HasClam && petals!=null)
                for(int i=0;i<petals.Length;i++)
                {
                    float breathe=Mathf.Sin(t*.85f+i*.9f)*3f;
                    float openAngle=-12+breathe, closedAngle=78;
                    petals[i].localRotation=Quaternion.Slerp(petals[i].localRotation,
                        Quaternion.Euler(state.ClamClosed?closedAngle:openAngle,0,0),1-Mathf.Exp(-Time.deltaTime*(state.ClamClosed?14:5)));
                }
            if(state.HasEel && !eel)
            {
                MakeEel();
                eel.localScale=Vector3.one*tuning.eelScale;
            }
            if(eel)PresentEelOnly(state);
            kraken.gameObject.SetActive(state.HasKraken);
            if (state.HasKraken)
            {
                float breath = Mathf.Sin(t * .9f) * .035f;
                float emerge = state.KrakenPhase == 1 ? .72f : state.KrakenPhase == 2 ? 1f : 0;
                krakenMantle.localPosition = Vector3.Lerp(krakenMantle.localPosition,Vector3.up * (emerge * 1.2f + breath),blend);
                krakenMantle.localScale = new Vector3(1 + breath,1 - breath * .5f,1 + breath);

                Vector3 rest=new(-4.2f,.15f,3.45f);
                Vector3 destination=state.KrakenPhase is 1 or 2?kraken.InverseTransformPoint(state.Sweep):rest;
                if(state.KrakenPhase==1)destination=Vector3.Lerp(rest,destination,.38f)+Vector3.up*1.8f;
                if(state.KrakenPhase==2)destination+=Vector3.up*.33f;
                var oldTip=strikingArm.Path[strikingArm.Count-1];
                var tip=first?rest:Vector3.Lerp(oldTip,destination,1-Mathf.Exp(-Time.deltaTime*(state.KrakenPhase==2?13:4)));
                for(int i=0;i<strikingArm.Count;i++)
                {
                    float u=i/(float)(strikingArm.Count-1);
                    strikingArm.Path[i]=Vector3.Lerp(Vector3.forward,tip,u)+Vector3.up*Mathf.Sin(u*Mathf.PI)*(1.1f+tip.magnitude*.12f)+Vector3.right*Mathf.Sin(u*4+t*1.5f)*.48f*u;
                }
                strikingArm.Deform();
                if(previousKraken!=state.KrakenPhase)
                {
                    if(state.KrakenPhase==1)
                    {
                        warning.position=new Vector3(state.Sweep.x,-16.8f,state.Sweep.z);
                        var start=state.Sweep+Vector3.up*.1f;
                        float closest=float.PositiveInfinity;
                        foreach(var hit in Physics.RaycastAll(start,Vector3.down,40,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                        {
                            if(hit.distance>=closest || hit.collider.GetComponentInParent<DiverMotor>()!=null || hit.normal.y<.45f)continue;
                            closest=hit.distance;warning.position=hit.point+hit.normal*.12f;
                            shadow.rotation=Quaternion.FromToRotation(Vector3.up,hit.normal);
                        }
                        shadow.position=warning.position;shadow.gameObject.SetActive(true);
                        silt.Play();
                    }
                    else if(state.KrakenPhase!=2){silt.Stop();shadow.gameObject.SetActive(false);}
                }
            }
            if (!state.HasKraken && shadow.gameObject.activeSelf) { silt.Stop(); shadow.gameObject.SetActive(false); }
            previousKraken=state.KrakenPhase;first=false;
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
