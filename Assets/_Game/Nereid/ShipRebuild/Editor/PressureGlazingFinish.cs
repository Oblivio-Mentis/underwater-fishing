using System;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    // Glazing floats inside each metal socket to allow for thermal expansion. Keep coincident glass end
    // faces out of the picture, with the overlap and the fasteners confined inside the metal.
    public static class PressureGlazingFinish
    {
        const string Base="Assets/_Game/Nereid/ShipRebuild";
        public static void Apply()
        {
            var ship=Object.FindAnyObjectByType<NereidVessel>().transform;
            var kit=ship.Find("Fitted pressure boundaries");
            if(!kit)throw new InvalidOperationException("Fit pressure boundaries before seating the windows.");
            if(kit.Find("Wheelhouse mullion shoes"))return;
            foreach(Transform t in ship.Find("Watch deck revision/Pressure glazing"))
            {
                var size=t.localScale;
                switch(t.name)
                {
                    case "Laminated pressure pane": size.y-=.20f;size.z-=.18f;break;
                    case "Pressure mullion": size.y-=.20f;break;
                    case "Welded sill": size.z-=.024f;break;
                    default:continue;
                }
                t.localScale=size;
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            }

            // Keep the backing wedge within the existing curved exterior casting. At a grazing angle
            // the former flat outer ends otherwise puncture the casting below the two corner posts.
            var backing=kit.Find("Command screen pressure sill").GetComponent<MeshFilter>().sharedMesh;
            var vertices=backing.vertices;
            for(int i=0;i<vertices.Length;i++)
            {
                var v=vertices[i];float y=v.y+5;
                float inset=Mathf.Clamp01((5.405f-y)/1.26f);
                v.x*=1f-.15f*inset;v.z+=1.36f*inset;vertices[i]=v;
            }
            backing.vertices=vertices;backing.RecalculateNormals();backing.RecalculateBounds();backing.RecalculateTangents();
            EditorUtility.SetDirty(backing);
            var col=kit.Find("Command screen pressure sill").GetComponent<MeshCollider>();
            col.sharedMesh=null;col.sharedMesh=backing;

            var seat=new OceanEnvelopeMesh(kit,"Wheelhouse mullion shoes",new(0,5.4f,-28.4f));
            var rubber=Mat("Reinforced hose rubber");var steel=Mat("Machined titanium");var enamel=Mat("Petrol marine enamel");
            foreach(int side in new[]{-1,1})
            {
                foreach(float z in new[]{-30.421f,-27.693f,-24.965f})
                {
                    float longShoe=z< -29 || z> -26?.17f:.24f;
                    Vector3 p=new(side*4.34f,5.4f,z);
                    Casting(p,.254f,longShoe,1);
                    Casting(p+Vector3.up*1.52f,.254f,longShoe,-1);
                }
            }
            seat.Save(Base+"/Meshes/Pressure liners/Wheelhouse mullion shoes.asset");

            void Casting(Vector3 p,float w,float l,int sign)
            {
                Vector3 Ring(int i,float scale,float y)
                {
                    float cut=.045f; Vector2[] outline={new(-w+cut,-l),new(w-cut,-l),new(w,-l+cut),new(w,l-cut),
                        new(w-cut,l),new(-w+cut,l),new(-w,l-cut),new(-w,-l+cut)};
                    var v=outline[i]*scale;return p+new Vector3(v.x,y*sign,v.y);
                }
                for(int i=0;i<8;i++){
                    int j=(i+1)%8;
                    var a=Ring(i,1,0);var b=Ring(j,1,0);var c=Ring(j,1,.056f);var d=Ring(i,1,.056f);
                    var radial=(a+b)*.5f-p;radial.y=0;
                    seat.Quad(rubber,a,b,c,d,radial);
                    var e=Ring(j,.94f,.075f);var f=Ring(i,.94f,.075f);
                    seat.Quad(steel,d,c,e,f,radial);
                    var g=Ring(j,.85f,.178f);var h=Ring(i,.85f,.178f);
                    seat.Quad(enamel,f,e,g,h,radial);
                    var top=p+Vector3.up*sign*.178f;seat.Quad(enamel,h,g,top,top,Vector3.up*sign);
                }
            }
        }
        static Material Mat(string name)=>AssetDatabase.LoadAssetAtPath<Material>(Base+"/Materials/"+name+".mat");
    }
}
