using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Raid
{
    // Fullscreen in-scatter of the water column. The pass integrates daylight and
    // every active lamp along the camera ray at half resolution, then composites the
    // same Beer-Lambert transmittance over the scene at full resolution.
    public sealed class VolumetricWaterFeature : ScriptableRendererFeature
    {
        [SerializeField] Shader shader;
        VolumetricWaterPass pass;
        Material material;

        public override void Create()
        {
            if (shader == null) shader = Shader.Find("Hidden/RAID/Volumetric Water");
            if (shader == null) return;
            if (material == null) material = CoreUtils.CreateEngineMaterial(shader);
            pass = new VolumetricWaterPass(material)
            {
                // Transparent glass, searchlight cones and additive water effects render
                // after this pass and keep their own optics: a depth-buffer veil would
                // otherwise sample the water behind them and milk them over. Running
                // before the opaque-texture copy lets refraction (fishing wakes,
                // pressure fronts) bend the already veiled scene instead of a clear one
                // that pops through every occluder at range.
                renderPassEvent = RenderPassEvent.AfterRenderingSkybox
            };
            pass.ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (pass == null || material == null) return;
            var camera = renderingData.cameraData.camera;
            if (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView) return;
            var look = UnderwaterLook.Instance;
            if (look == null || look.VolumetricStrength <= .001f) return;
            renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(material);
            material = null;
        }
    }

    sealed class VolumetricWaterPass : ScriptableRenderPass
    {
        static readonly int ColorCopy = Shader.PropertyToID("_VolumetricColor");
        static readonly int BlitTexture = Shader.PropertyToID("_BlitTexture");
        static readonly int BlitScaleBias = Shader.PropertyToID("_BlitScaleBias");
        static readonly int HalfTexel = Shader.PropertyToID("_HalfTexel");
        static readonly MaterialPropertyBlock Properties = new();
        static readonly ProfilingSampler ScatterProfile = new("Volumetric water scatter");
        static readonly ProfilingSampler CompositeProfile = new("Volumetric water composite");
        readonly Material material;

        sealed class ScatterData
        {
            internal Material material;
            internal TextureHandle source;
            internal TextureHandle half;
        }

        sealed class CompositeData
        {
            internal Material material;
            internal TextureHandle half;
            internal TextureHandle copy;
            internal int halfWidth, halfHeight;
        }

        public VolumetricWaterPass(Material material)
        {
            this.material = material;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            var cameraData = frameData.Get<UniversalCameraData>();
            if (!resources.cameraColor.IsValid()) return;
            if (cameraData.cameraType == CameraType.Preview || cameraData.cameraType == CameraType.Reflection) return;

            var source = resources.cameraColor;
            var copyDescriptor = renderGraph.GetTextureDesc(source);
            copyDescriptor.name = "_VolumetricColor";
            copyDescriptor.clearBuffer = false;
            var copy = renderGraph.CreateTexture(copyDescriptor);
            renderGraph.AddBlitPass(source, copy, Vector2.one, Vector2.zero, passName: "Volumetric color copy");

            var halfDescriptor = copyDescriptor;
            halfDescriptor.name = "_VolumetricHalf";
            halfDescriptor.width = Mathf.Max(1, copyDescriptor.width / 2);
            halfDescriptor.height = Mathf.Max(1, copyDescriptor.height / 2);
            halfDescriptor.clearBuffer = true;
            // Float precision: the in-scatter is a dim, smooth gradient, and an 8-bit
            // colour buffer turns its march into visible horizontal steps.
            halfDescriptor.format = UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat;
            var half = renderGraph.CreateTexture(halfDescriptor);

            using (var builder = renderGraph.AddRasterRenderPass<ScatterData>("Volumetric water scatter", out var scatter, ScatterProfile))
            {
                scatter.material = material;
                scatter.source = source;
                scatter.half = half;
                builder.UseTexture(resources.cameraDepthTexture, AccessFlags.Read);
                builder.SetRenderAttachment(half, 0, AccessFlags.Write);
                builder.SetRenderFunc(static (ScatterData data, RasterGraphContext context) =>
                {
                    Blitter.BlitTexture(context.cmd, data.source, new Vector4(1, 1, 0, 0), data.material, 0);
                });
            }

            using (var builder = renderGraph.AddRasterRenderPass<CompositeData>("Volumetric water composite", out var composite, CompositeProfile))
            {
                composite.material = material;
                composite.half = half;
                composite.copy = copy;
                composite.halfWidth = halfDescriptor.width;
                composite.halfHeight = halfDescriptor.height;
                builder.UseTexture(half, AccessFlags.Read);
                builder.UseTexture(copy, AccessFlags.Read);
                builder.UseTexture(resources.cameraDepthTexture, AccessFlags.Read);
                builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.Write);
                builder.SetRenderFunc(static (CompositeData data, RasterGraphContext context) =>
                {
                    // Two inputs in one draw: the half-resolution in-scatter and the
                    // untouched scene colour. Property blocks keep global state intact.
                    Properties.Clear();
                    Properties.SetTexture(BlitTexture, data.half);
                    Properties.SetTexture(ColorCopy, data.copy);
                    Properties.SetVector(BlitScaleBias, new Vector4(1, 1, 0, 0));
                    // The tap offsets belong to the half-resolution buffer; for a
                    // property-block texture Unity does not refresh _BlitTexture_TexelSize.
                    Properties.SetVector(HalfTexel, new Vector4(1f / data.halfWidth, 1f / data.halfHeight,
                        data.halfWidth, data.halfHeight));
                    context.cmd.DrawProcedural(Matrix4x4.identity, data.material, 1, MeshTopology.Triangles, 3, 1, Properties);
                });
            }
        }
    }
}
