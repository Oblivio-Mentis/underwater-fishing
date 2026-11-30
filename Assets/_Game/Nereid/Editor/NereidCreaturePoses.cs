using UnityEditor;
using System.Collections.Generic;
using UnityEngine;

namespace Raid.Nereid.Editor
{
    // FBX is authored in metres in the bow frame. Bake once while the full mesh is readable.
    // Renderers and mesh topology stay intact for existing scene references and physics.
    public sealed class NereidCreaturePoses : AssetPostprocessor
    {
        const string CreaturePath = "Assets/_Game/Nereid/Art/Creature/Nereid_BowCreature.fbx";
        static readonly Vector3[][] Arms = {
            new[]{new Vector3(5.8f,8.7f,22),new(10.3f,11.5f,17.5f),new(15.2f,11.6f,10),new(17,8,3),new(15.2f,4,-1.5f),new(13.7f,3.5f,-4),new(13.6f,5,-3)},
            new[]{new Vector3(6.5f,4.7f,23),new(11.3f,4,20),new(16.2f,.5f,14.5f),new(16,-3.5f,8),new(12.7f,-6,3.5f),new(10.9f,-5.2f,2.5f),new(11.7f,-3.5f,5)},
            new[]{new Vector3(4.8f,.55f,21),new(8,-2.8f,18),new(11,-7.2f,13),new(9,-10,7.3f),new(5.5f,-10.2f,4.8f),new(3.8f,-9.1f,6),new(5.1f,-8.6f,8)},
            new[]{new Vector3(5.45f,1,19.5f),new(8,0,18),new(11,3,15.3f),new(10,5.8f,12.8f),new(8,5.4f,12.1f),new(7.4f,3.9f,13.3f),new(8.6f,3.4f,14.5f)}
        };

        // The original field above also drives neighboring mantle folds. Only the UV2-marked
        // vertices of the repositioned short pair follow its new exterior articulation path.
        static readonly Vector3[] outerFeelers = new[]{new Vector3(5.45f,1,19.5f),new(8.9f,1.35f,20.6f),new(12.35f,2.85f,19.5f),new(15.3f,4.9f,17.3f),new(16.05f,5.45f,15.1f),new(15.65f,4.29f,14.11f),new(15.30f,3.55f,15.15f)};

        public override uint GetVersion() => 7;

        void OnPostprocessModel(GameObject imported)
        {
            if (assetPath != CreaturePath) return;
            foreach (var filter in imported.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                var vertices = mesh.vertices;
                var feelers = mesh.uv2;
                var breath = new Vector3[vertices.Length];
                var sine = new Vector3[vertices.Length];
                var cosine = new Vector3[vertices.Length];
                bool skin=filter.name.Contains("CreatureSkin");
                bool lowerLid=filter.name.Contains("CreatureGill");
                bool tissue=skin || lowerLid || filter.name.Contains("CreatureDark");
                var anatomy=tissue ? new List<Vector4>(vertices.Length) : null;
                var lids=skin || lowerLid ? new Vector3[vertices.Length] : null;
                var model = imported.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var inverse = model.inverse;
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector3 displayed=model.MultiplyPoint3x4(vertices[i]);
                    Vector3 p=NereidBowProfile03.ToRest(displayed);
                    Vector3 DisplayDelta(Vector3 delta) => inverse.MultiplyVector(NereidBowProfile03.ToModel(p+delta)-displayed);
                    // The mantle, gill slits and plates expand around the fixed feeding collar.
                    float chest = Mathf.SmoothStep(0,1,Mathf.InverseLerp(17,25,p.z)) *
                        Mathf.SmoothStep(0,1,Mathf.InverseLerp(40,33,p.z));
                    // Lateral gill bellows flare beneath the eyes while the posterior sac takes a shallower breath.
                    float lateral = Mathf.Exp(-Mathf.Pow((Mathf.Abs(p.x)-6.7f)/2.5f,2)-
                                              Mathf.Pow((p.y-5.5f)/2.0f,2)-Mathf.Pow((p.z-29.5f)/4.2f,2));
                    float chamber = Mathf.Exp(-Mathf.Pow((p.z-29)/5.1f,2));
                    var inhale = new Vector3(p.x*.040f,(p.y-3.4f)*.043f,.12f)*chest;
                    inhale += new Vector3(Mathf.Sign(p.x)*.31f,.13f,-.095f)*lateral;
                    inhale.y += .13f*chamber*chest;
                    breath[i] = DisplayDelta(inhale);
                    if (tissue)
                    {
                        float side=Mathf.Sign(p.x);
                        float flank=Mathf.Clamp01((Mathf.Abs(p.x)-1.7f)*.27f);
                        // Curved timing lines bend around the cheeks and broad sac at different depths.
                        float fold=.055f*Mathf.Sin(p.y*.57f+Mathf.Abs(p.x)*.41f+p.z*.28f+side*.35f);
                        float along=(p.z-16.0f)/24.0f+(p.y-5)*.017f+side*.016f+fold;
                        float saddle=Mathf.Exp(-Mathf.Pow((p.z-22.1f)/3.45f,2))*flank;
                        anatomy.Add(new Vector4(along,flank,lateral,saddle));
                        if (lids!=null)
                        {
                            float y=p.y-(side>0 ? 6.51f : 6.32f);
                            float z=p.z-(side>0 ? 26.43f : 26.74f);
                            float opening=Mathf.Clamp01(1-z*z/(1.68f*1.68f));
                            float lidBand=lowerLid ? -y : y;
                            float lid=opening*Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.03f,.30f,lidBand))*
                                Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.3f,.62f,lidBand))*flank;
                            lids[i]=DisplayDelta(new Vector3(side*.10f,
                                lowerLid ? .13f : -.49f,-.04f)*lid);
                        }
                    }
                    if(p.z>22) continue;
                    ArmPose(p,feelers.Length == vertices.Length && feelers[i].x > .5f,out Vector3 a,out Vector3 b);
                    sine[i]=DisplayDelta(a);
                    cosine[i]=DisplayDelta(b);
                }
                if (anatomy!=null) mesh.SetUVs(2,anatomy);
                if (lids!=null) mesh.AddBlendShapeFrame("NereidLids",100,lids,null,null);
                mesh.AddBlendShapeFrame("NereidInhale",100,breath,null,null);
                mesh.AddBlendShapeFrame("NereidReach",100,sine,null,null);
                mesh.AddBlendShapeFrame("NereidCurl",100,cosine,null,null);
            }
        }

        static void ArmPose(Vector3 point,bool outerFeeler,out Vector3 sine,out Vector3 cosine)
        {
            float side = Mathf.Sign(point.x);
            point.x = Mathf.Abs(point.x);
            float closest = float.PositiveInfinity, t = 0;
            int arm = 0;
            for (int k=outerFeeler ? 3 : 0;k<Arms.Length;k++)
            {
                var path=outerFeeler ? outerFeelers : Arms[k];
                for(int i=1;i<path.Length;i++)
                {
                    var start=path[i-1];
                    var segment=path[i]-start;
                    float u=Mathf.Clamp01(Vector3.Dot(point-start,segment)/segment.sqrMagnitude);
                    float distance=(point-(start+segment*u)).sqrMagnitude;
                    if(distance>=closest) continue;
                    closest=distance;
                    arm=k;
                    t=(i-1+u)/(path.Length-1);
                }
            }
            sine=cosine=Vector3.zero;
            if(closest>5 || t<.12f) return;
            // The mid-arm is pressed against the hull. Most displacement occurs beyond this contact.
            float reach=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.53f,1,t));
            float flex=.12f*Mathf.Pow(Mathf.Sin(Mathf.InverseLerp(.13f,.53f,t)*Mathf.PI),2);
            float amplitude=reach*1.04f+flex;
            float phase=arm*1.81f+side*.86f-t*3.9f;
            var outward=new Vector3(side*.57f,.54f,.24f)*amplitude;
            var curl=new Vector3(side*.17f,-.32f,.62f)*amplitude;
            sine=outward*Mathf.Cos(phase)-curl*Mathf.Sin(phase);
            cosine=outward*Mathf.Sin(phase)+curl*Mathf.Cos(phase);
        }
    }
}
