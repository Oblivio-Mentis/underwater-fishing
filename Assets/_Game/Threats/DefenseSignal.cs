using System.Collections.Generic;
using UnityEngine;

namespace Raid
{
    internal sealed class DefenseSignal : MonoBehaviour
    {
        struct Surface
        {
            public Renderer skin, mask, edge;
            public Mesh hull;
        }

        static Material mask, edge;
        static readonly int Opacity=Shader.PropertyToID("_Opacity");
        static readonly int Width=Shader.PropertyToID("_Width");
        readonly List<Surface> surfaces=new();
        MaterialPropertyBlock ink;
        float reveal;

        internal static DefenseSignal Attach(Transform model)
        {
            if(!model)return null;
            var shader=Resources.Load<Shader>("RaidFishOutline");
            if(!shader)return null;
            if(!mask)
            {
                mask=DroppedItemView.OutlinePass(shader,0,Color.clear,2995,true,16);
                edge=DroppedItemView.OutlinePass(shader,2f,new Color(1f,.105f,.074f,.86f),3008,false,16);
            }
            var signal=model.gameObject.AddComponent<DefenseSignal>();
            signal.ink=new MaterialPropertyBlock();
            foreach(var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                if(renderer.GetComponent<SquidTongueView>())continue;
                var skin=renderer as SkinnedMeshRenderer;
                var mesh=skin?skin.sharedMesh:renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if(!mesh)continue;
                var hull=mesh.isReadable?DroppedItemView.CreateOutlineHull(mesh,skin):null;
                signal.surfaces.Add(new Surface{
                    skin=renderer,hull=hull,mask=DroppedItemView.OutlinePart(renderer,hull?hull:mesh,mask,"Defense silhouette"),
                    edge=DroppedItemView.OutlinePart(renderer,hull?hull:mesh,edge,"Defense silhouette")
                });
            }
            return signal;
        }

        internal void Present(bool active,bool rescue=false,RemoraStretch stretch=default)
        {
            if(!active && reveal<=0)return;
            reveal=Mathf.MoveTowards(reveal,active?1:0,Time.deltaTime*(rescue?5f:2.6f));
            float coverage=Mathf.SmoothStep(0,1,reveal);
            var camera=UnderwaterLook.Instance?UnderwaterLook.Instance.DiverCamera:null;
            float far=camera?Mathf.InverseLerp(4f,20f,Vector3.Distance(transform.position,camera.transform.position)):1f;
            float beat=.5f+.5f*Mathf.Sin(Time.time*(rescue?6f:3.6f)+transform.position.x*.055f);
            float alpha=Mathf.Lerp(rescue?.57f:.29f,rescue?.92f:.78f,far);
            ink.SetFloat(Opacity,alpha*coverage*Mathf.Lerp(.80f,1,beat));
            float width=Mathf.Lerp(rescue?1.35f:.82f,rescue?2.65f:2.20f,far);
            stretch.Apply(ink);
            foreach(var part in surfaces)
            {
                bool enabled=reveal>0 && part.skin && part.skin.enabled;
                part.mask.enabled=part.edge.enabled=enabled;
                if(enabled)
                {
                    ink.SetFloat(Width,0);
                    part.mask.SetPropertyBlock(ink);
                    ink.SetFloat(Width,width);
                    part.edge.SetPropertyBlock(ink);
                }
            }
        }

        void OnDestroy()
        {
            foreach(var part in surfaces)if(part.hull)Destroy(part.hull);
        }
    }
}
