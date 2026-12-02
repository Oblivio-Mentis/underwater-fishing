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
        public override uint GetVersion() => 13;

        void OnPostprocessModel(GameObject imported)
        {
            if (assetPath != CreaturePath && assetPath != "Assets/_Game/Nereid/Resources/NereidBowDistance.fbx") return;
            foreach (var filter in imported.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                var vertices = mesh.vertices;
                var armCoordinates = mesh.uv2;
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
                var portIris=NereidBowProfile03.ToModel(new Vector3(0,7.86f,29.46f));
                var starboardIris=NereidBowProfile03.ToModel(new Vector3(0,8.02f,29.25f));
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
                    Vector3 expansion=NereidBowProfile03.ToModel(p+inhale)-displayed;
                    expansion.y*=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-22,-17,displayed.y));
                    breath[i]=inverse.MultiplyVector(expansion);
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
                            var iris=side>0 ? starboardIris : portIris;
                            float y=(displayed.y-iris.y-.38f*(displayed.z-iris.z))/4.24f;
                            float z=p.z-(side>0 ? 29.25f : 29.46f);
                            float opening=Mathf.Clamp01(1-z*z/(2.08f*2.08f));
                            float lidBand=lowerLid ? -y : y;
                            float lid=opening*Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.03f,.30f,lidBand))*
                                Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.3f,.62f,lidBand))*flank;
                            lids[i]=DisplayDelta(new Vector3(side*.10f,
                                lowerLid ? .10f : -.34f,-.04f)*lid);
                        }
                    }
                    if (armCoordinates.Length != vertices.Length || armCoordinates[i].x < .5f) continue;
                    int arm = Mathf.RoundToInt(armCoordinates[i].x) - 1;
                    ArmPose(arm, Mathf.Sign(displayed.x), armCoordinates[i].y, out Vector3 a, out Vector3 b);
                    sine[i]=inverse.MultiplyVector(a);
                    cosine[i]=inverse.MultiplyVector(b);
                }
                if (anatomy!=null) mesh.SetUVs(2,anatomy);
                if (lids!=null) mesh.AddBlendShapeFrame("NereidLids",100,lids,null,null);
                mesh.AddBlendShapeFrame("NereidInhale",100,breath,null,null);
                mesh.AddBlendShapeFrame("NereidReach",100,sine,null,null);
                mesh.AddBlendShapeFrame("NereidCurl",100,cosine,null,null);
            }
        }

        // UV2 identifies the arm and its longitudinal coordinate on skin, cups and folds.
        static void ArmPose(int arm, float side, float t, out Vector3 sine, out Vector3 cosine)
        {
            // The mid-arm is pressed against the hull. Most displacement occurs beyond this contact.
            float reach=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.53f,1,t));
            float flex=.12f*Mathf.Pow(Mathf.Sin(Mathf.InverseLerp(.13f,.53f,t)*Mathf.PI),2);
            float amplitude=reach*1.04f+flex;
            float phase=arm*1.81f+side*.86f-t*3.9f;
            var outward=new Vector3(side*.57f,.54f,.24f)*amplitude;
            var curl=new Vector3(side*.17f,-.32f,.62f)*amplitude;
            // Planted tips slide along the bed and barely lift during the idle stroke.
            if (arm != 0) { outward.y *= .06f; curl.y *= .06f; }
            sine=outward*Mathf.Cos(phase)-curl*Mathf.Sin(phase);
            cosine=outward*Mathf.Sin(phase)+curl*Mathf.Cos(phase);
        }
    }
}
