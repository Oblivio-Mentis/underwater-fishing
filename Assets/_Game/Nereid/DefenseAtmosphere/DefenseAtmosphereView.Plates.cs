#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using UnityEngine;

namespace Raid.Nereid
{
    public sealed partial class DefenseAtmosphereView
    {
        internal void CaptureBankPlates(string folder,Camera camera)
        {
            Directory.CreateDirectory(folder);
            const int width=1440;
            void Capture(string name)=>UI.UiQaProbe.CapturePeerCamera(System.IO.Path.Combine(folder,name+".png"),width,false);
            using var log=new StreamWriter(System.IO.Path.Combine(folder,"sources.tsv"));
            log.WriteLine(FormattableString.Invariant($"camera\t{camera.transform.position:F2}\t{camera.transform.forward:F3}\tnear {camera.nearClipPlane:F2}\tfar {camera.farClipPlane:F1}\tfov {camera.fieldOfView:F1}\tmask {camera.cullingMask}"));
            log.WriteLine("species\tshader\tbody-queue\tdrawn-layer\tpaint\teye-queue\thalo-queue\tshader-range\tcentres-in-view\treflective-centres\tclosest-eye-range\tfirst-ray-collider");
            foreach(var batch in cloud)
            {
                if(batch==null)continue;
                int visible=0,eyes=0,kind=System.Array.IndexOf(cloud,batch);
                float nearest=float.PositiveInfinity;
                string hitName="none";
                for(int i=0;i<batch.count;i++)
                {
                    Vector3 delta=(Vector3)batch.points[i]-camera.transform.position;
                    Vector3 pixel=camera.WorldToViewportPoint((Vector3)batch.points[i]);
                    if(pixel.z<=camera.nearClipPlane || pixel.z>=camera.farClipPlane || pixel.x<0 || pixel.x>1 || pixel.y<0 || pixel.y>1 ||
                        delta.magnitude>=batch.properties.GetFloat(Range))continue;
                    visible++;
                    if(!ReflectiveEyes(kind,i))continue;
                    eyes++;
                    if(delta.magnitude>=nearest)continue;
                    nearest=delta.magnitude;
                    hitName=Physics.Raycast(camera.transform.position,delta.normalized,out var hit,nearest,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)?
                        hit.collider.name:"clear";
                }
                var surfaces=batch.renderer.sharedMaterials;
                var paint=batch.properties.GetTexture(BankPaint);
                log.WriteLine(FormattableString.Invariant($"{ModelNames[kind]}\t{surfaces[0].shader.name}\t{surfaces[0].renderQueue}\t{(camera.cullingMask&(1<<batch.renderer.gameObject.layer))!=0}\t{(paint?paint.name:"missing")}\t{surfaces[1].renderQueue}\t{surfaces[2].renderQueue}\t{batch.properties.GetFloat(Range):F1}\t{visible}\t{eyes}\t{nearest:F1}\t{hitName}"));
            }
            // Submit every comparison on the owned camera in a single frame, using
            // the same transform, aspect, network state, animation pose and lights.
            Capture("01-painted");
            try
            {
                var muted=new MaterialPropertyBlock();
                foreach(var batch in cloud)
                {
                    if(batch==null)continue;
                    batch.renderer.GetPropertyBlock(muted);
                    muted.SetFloat(Glow,0);
                    batch.renderer.SetPropertyBlock(muted);
                }
                Capture("02-no-eyes");
                foreach(var batch in cloud)
                {
                    if(batch==null)continue;
                    batch.renderer.GetPropertyBlock(muted);
                    muted.SetTexture(BankPaint,Texture2D.grayTexture);
                    batch.renderer.SetPropertyBlock(muted);
                }
                Capture("03-no-paint-or-eyes");
                foreach(var batch in cloud)if(batch!=null)batch.renderer.forceRenderingOff=true;
                Capture("04-no-distant-school");
            }
            finally
            {
                foreach(var batch in cloud)
                {
                    if(batch==null)continue;
                    batch.renderer.forceRenderingOff=false;
                    batch.renderer.SetPropertyBlock(batch.properties);
                }
            }
        }
    }
}
#endif
