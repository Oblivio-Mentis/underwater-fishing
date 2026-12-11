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
        public override uint GetVersion() => 17;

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
                bool cornea=filter.name.Contains("CreatureEye");
                var optics=cornea?mesh.uv:null;
                var lids=skin || lowerLid || cornea ? new Vector3[vertices.Length] : null;
                var model = imported.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var inverse = model.inverse;
                var swallowNeck=new Vector3[vertices.Length];
                var swallowSac=new Vector3[vertices.Length];
                // Measured orbital centres in the same bow-space metres as both published LODs.
                var portIris=new Vector3(-5.695f,11.04f,33.969f);
                var starboardIris=new Vector3(6.415f,11.38f,34.565f);
                for (int i=0;i<vertices.Length;i++)
                {
                    Vector3 p=model.MultiplyPoint3x4(vertices[i]);
                    float side=Mathf.Sign(p.x);
                    bool arm=armCoordinates.Length==vertices.Length && armCoordinates[i].x>=.5f;
                    float t=arm ? armCoordinates[i].y : 0f;
                    float free=arm ? 1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.16f,.69f,t)) : 1f;
                    float cuff=Mathf.SmoothStep(0,1,Mathf.InverseLerp(20.3f,29.3f,p.z));
                    float sac=Mathf.Exp(-Mathf.Pow((p.z-44.5f)/7.6f,2));
                    float neck=Mathf.Exp(-Mathf.Pow((p.z-31.7f)/5.7f,2));
                    float gill=Mathf.Exp(-Mathf.Pow((Mathf.Abs(p.x)-6.4f)/2.4f,2)-
                        Mathf.Pow((p.y-8.8f)/2.5f,2)-Mathf.Pow((p.z-37.6f)/4.3f,2));
                    float along=Mathf.InverseLerp(19.8f,53f,p.z);
                    float flank=Mathf.Clamp01((Mathf.Abs(p.x)-1.4f)*.35f);
                    Vector3 radial=new Vector3(p.x*.095f,(p.y-7.9f)*.10f,.19f);
                    Vector3 filling=(radial*(.51f+sac*.75f)+new Vector3(side*.22f,.13f,.10f)*gill)*cuff*free;
                    breath[i]=inverse.MultiplyVector(filling);
                    swallowNeck[i]=inverse.MultiplyVector((radial*.95f+Vector3.forward*.43f)*neck*cuff*free);
                    swallowSac[i]=inverse.MultiplyVector((radial*.89f+Vector3.up*.29f)*sac*cuff*free);
                    if(tissue)
                    {
                        float fold=.025f*Mathf.Sin(p.y*.38f+p.x*.20f);
                        anatomy.Add(new Vector4(along+fold,flank,gill,neck));
                    }
                    if(lids!=null)
                    {
                        var orbit=side>0 ? starboardIris : portIris;
                        float dz=p.z-orbit.z;
                        float h=(p.y-orbit.y+.065f*dz)/.98f;
                        float rim=Mathf.Clamp01(1f-dz*dz/2.5f);
                        float upper=rim*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.07f,.45f,h))*
                            Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.7f,.70f,h))*Mathf.Clamp01(1-Mathf.Abs(p.x-orbit.x)/1.5f);
                        if(cornea)
                        {
                            float radius=(optics[i]*2-Vector2.one).magnitude;
                            upper*=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.62f,.96f,radius));
                        }
                        lids[i]=inverse.MultiplyVector(new Vector3(side*.065f,-.41f,-.03f)*upper);
                    }
                    if(!arm)continue;
                    ArmPose(Mathf.RoundToInt(armCoordinates[i].x)-1,side,t,out var a,out var b);
                    sine[i]=inverse.MultiplyVector(a);cosine[i]=inverse.MultiplyVector(b);
                }
                mesh.AddBlendShapeFrame("NereidSwallowNeck",100,swallowNeck,null,null);
                mesh.AddBlendShapeFrame("NereidSwallowSac",100,swallowSac,null,null);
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
            // The distal sucker pad carries load. The free elbow and web take up slack
            // in a travelling muscle wave without dragging the sealed tip across steel.
            float free=Mathf.Sin(Mathf.PI*Mathf.InverseLerp(.045f,.84f,t));
            float amplitude=free*free;
            float phase=arm*1.77f+side*.37f-t*4.85f;
            var outward=new Vector3(side*.56f,.40f+.16f*Mathf.Cos(arm),.22f)*amplitude;
            var curl=new Vector3(-side*.16f,.26f,.63f)*amplitude;
            sine=outward*Mathf.Cos(phase)-curl*Mathf.Sin(phase);
            cosine=outward*Mathf.Sin(phase)+curl*Mathf.Cos(phase);
        }
    }
}
