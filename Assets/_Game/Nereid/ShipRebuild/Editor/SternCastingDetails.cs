using System;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    // Raised maintenance plates follow the machined transom. Fasteners and wear ribs share a mesh
    // per side, so each assembly can be moved or re-finished as one scene object.
    public static class SternCastingDetails
    {
        const string Base="Assets/_Game/Nereid/ShipRebuild";
        const string Dir=Base+"/Meshes/Pressure liners";
        static Transform ship, fittings;
        static MeshCollider transom;
        static Material carbon, gunmetal, plate, polished;
        static Material Finish(string n) => AssetDatabase.LoadAssetAtPath<Material>(Base+"/OceanEnvelope/Materials/"+n+".mat");

        public static void Apply()
        {
            ship=Object.FindAnyObjectByType<NereidVessel>().transform;
            fittings=ship.Find("Fitted pressure boundaries");
            if (!fittings) throw new InvalidOperationException("Fit the boarding transom first.");
            if(fittings.Find("Port transom access cheek"))return;
            transom=fittings.Find("Welded stern transom and boarding throat").GetComponent<MeshCollider>();
            Physics.SyncTransforms();
            carbon=Finish("Recessed acoustic rubber"); gunmetal=Finish("Weathered petrol enamel");
            plate=Finish("Oxidised pressure plate"); polished=Finish("Brushed clamp steel");

            // Independent joined skins with a dark narrow reveal along the lip, not markings floated in front of the hull.
            foreach(int hand in new[]{-1,1})
            {
                var panel=new OceanEnvelopeMesh(fittings,(hand<0?"Port":"Starboard")+" transom access cheek",new(hand*2.39f,1.04f,-35.13f));
                void Cast(Vector2[] outline,float thickness,Material finish) {MakeCasting(panel,hand,outline,thickness,finish);}
                Cast(new Vector2[]{new(1.84f,1.94f),new(2.19f,2.13f),new(2.80f,2.03f),new(3.13f,1.67f),
                    new(3.10f,.51f),new(2.83f,.21f),new(2.37f,.30f),new(2.18f,.54f),new(2.16f,1.73f),new(1.84f,1.78f)},.055f,gunmetal);
                Cast(new Vector2[]{new(2.33f,1.90f),new(2.74f,1.91f),new(2.99f,1.64f),new(2.96f,.63f),
                    new(2.77f,.43f),new(2.49f,.47f),new(2.33f,.64f)},.102f,plate);
                Cast(new Vector2[]{new(1.76f,.05f),new(2.01f,.27f),new(2.39f,.08f),new(2.61f,-.21f),
                    new(2.46f,-.42f),new(2.28f,-.36f),new(2.09f,-.14f),new(1.84f,-.10f)},.059f,gunmetal);

                // Recessed service grip. The shallow bridge between its feet casts a real shadow.
                Vector2 gripA=new(2.62f,.76f),gripB=new(2.62f,1.47f);
                Vector3 a=At(hand,gripA,.122f), b=At(hand,gripB,.122f);
                panel.Ring(carbon,t=>Vector3.Lerp(a,b,t),.079f,1,6);
                panel.Ring(polished,t=>Vector3.Lerp(a,b,t)+Vector3.back*(.027f+Mathf.Sin(t*Mathf.PI)*.052f),.035f,4,8);
                foreach(Vector2 fastener in new Vector2[]{new(2.42f,.67f),new(2.44f,1.74f),new(2.81f,1.61f),new(2.80f,.63f),new(2.12f,.012f)})
                    Bolt(panel,hand,fastener,fastener.y<.1f?.073f:.121f);
                panel.Save(Dir+"/"+panel.node.name+".asset");
            }

            var brow=new OceanEnvelopeMesh(fittings,"Boarding lintel and scupper castings",new(0,2.61f,-35.13f));
            foreach(int hand in new[]{-1,1})
            {
                MakeCasting(brow,hand,new Vector2[]{new(.06f,2.28f),new(.25f,2.51f),new(1.49f,2.55f),
                    new(1.87f,2.30f),new(2.04f,2.07f),new(1.70f,2.13f),new(1.37f,2.32f),new(.24f,2.30f)},.068f,plate);
                MakeCasting(brow,hand,new Vector2[]{new(.18f,2.76f),new(.37f,2.89f),new(1.37f,2.85f),
                    new(1.54f,2.74f),new(1.32f,2.70f),new(.30f,2.71f)},.026f,gunmetal);
                MakeCasting(brow,hand,new Vector2[]{new(.16f,-.47f),new(1.33f,-.46f),new(1.59f,-.34f),
                    new(1.43f,-.57f),new(.46f,-.66f),new(.15f,-.60f)},.038f,gunmetal);
                foreach(var pos in new Vector2[]{new(.39f,2.401f),new(1.31f,2.414f)})Bolt(brow,hand,pos,.083f);
            }
            brow.Save(Dir+"/"+brow.node.name+".asset");
        }

        static Vector3 At(int hand,Vector2 p,float raised)
        {
            var origin=new Vector3(hand*p.x,p.y,-37.5f);
            if(!transom.Raycast(new Ray(ship.TransformPoint(origin),ship.forward),out var hit,4*ship.lossyScale.x))
                throw new InvalidOperationException("Outside transom at "+p);
            var position=ship.InverseTransformPoint(hit.point);
            return position+Vector3.back*raised;
        }

        static void MakeCasting(OceanEnvelopeMesh mesh,int hand,Vector2[] shape,float height,Material finish)
        {
            var centre=Vector2.zero;
            foreach(var p in shape)centre+=p;
            centre/=shape.Length;
            var centerFace=At(hand,centre,height+.008f);
            for(int i=0;i<shape.Length;i++)
            {
                Vector2 p=shape[i], q=shape[(i+1)%shape.Length];
                var a=At(hand,p,.001f);var b=At(hand,q,.001f);var c=At(hand,q,.020f);var d=At(hand,p,.020f);
                Vector3 outward=(a+b)*.5f-centerFace;outward.z=0;
                mesh.Quad(carbon,a,b,c,d,outward);
                var e=At(hand,Vector2.Lerp(q,centre,.085f),height);var f=At(hand,Vector2.Lerp(p,centre,.085f),height);
                mesh.Quad(gunmetal,d,c,e,f,(outward.normalized+Vector3.back).normalized);
                mesh.Quad(finish,f,e,centerFace,centerFace,Vector3.back);
            }
        }

        static void Bolt(OceanEnvelopeMesh mesh,int hand,Vector2 point,float raised)
        {
            var pos=At(hand,point,raised);const int n=6;
            // Captive hex head with a dark chamfer between cap and mounting face.
            Vector3 ring(float a,float r,float z)=>pos+new Vector3(Mathf.Cos(a)*r,Mathf.Sin(a)*r,z);
            for(int i=0;i<n;i++)
            {
                float a=i*Mathf.PI/3,b=(i+1)*Mathf.PI/3;
                mesh.Quad(carbon,ring(a,.052f,.010f),ring(b,.052f,.010f),ring(b,.045f,-.011f),ring(a,.045f,-.011f),Vector3.back);
                mesh.Quad(polished,ring(a,.045f,-.011f),ring(b,.045f,-.011f),pos+Vector3.back*.012f,pos+Vector3.back*.012f,Vector3.back);
            }
        }
    }
}

