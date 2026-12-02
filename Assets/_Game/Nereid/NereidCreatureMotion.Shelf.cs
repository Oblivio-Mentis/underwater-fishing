using UnityEngine;

namespace Raid.Nereid
{
    public sealed partial class NereidCreatureMotion
    {
        // The rest pose is sculpted on this plane in the bow model's metre coordinate system.
        const float SoleHeight = -22f;
        const int BedSamples = 33;
        static readonly int ContactBed = Shader.PropertyToID("_NereidContactBed");
        static readonly int ContactWindow = Shader.PropertyToID("_NereidContactWindow");
        static readonly int ContactPlane = Shader.PropertyToID("_NereidContactPlane");
        Texture2D contactMap;
        ProceduralReef sampledReef;
        MeshCollider sampledBed;

        void UpdateShelfContact()
        {
            var reef = ProceduralReef.Active;
            if (!reef || !reef.ShowingCoast || !reef.Bed)
            {
                if (contactMap) ClearShelfContact();
                return;
            }
            if (sampledReef == reef && sampledBed == reef.Bed && contactMap) return;
            ClearShelfContact();
            sampledReef = reef;
            sampledBed = reef.Bed;
            // Each texel records one sample of the actual collision surface. Only a
            // newly generated coast pays this cost; all skin materials share it.
            var bounds = new Bounds(transform.TransformPoint(new Vector3(0, SoleHeight, 25f)), Vector3.zero);
            foreach (float x in new[] {-45f, 45f})
                foreach (float z in new[] {-10f, 60f})
                    bounds.Encapsulate(transform.TransformPoint(new Vector3(x, SoleHeight, z)));
            float dx = Mathf.Max(.1f, bounds.size.x / (BedSamples - 1));
            float dz = Mathf.Max(.1f, bounds.size.z / (BedSamples - 1));
            float plane = bounds.center.y;
            float top = sampledBed.bounds.max.y + 2;
            var heights = new float[BedSamples * BedSamples];
            float low = 0, high = 0;
            for (int z = 0; z < BedSamples; z++)
            {
                for (int x = 0; x < BedSamples; x++)
                {
                    var origin = new Vector3(bounds.min.x + x * dx, top, bounds.min.z + z * dz);
                    if (!sampledBed.Raycast(new Ray(origin, Vector3.down), out var hit, sampledBed.bounds.size.y + 4))
                        continue;
                    float offset = hit.point.y - plane;
                    heights[z * BedSamples + x] = offset;
                    low = Mathf.Min(low, offset);
                    high = Mathf.Max(high, offset);
                }
            }
            var texels = new Color[heights.Length];
            for (int z = 0; z < BedSamples; z++)
            {
                for (int x = 0; x < BedSamples; x++)
                {
                    int i = z * BedSamples + x;
                    int west = Mathf.Max(0, x-1), east = Mathf.Min(BedSamples-1, x+1);
                    int south = Mathf.Max(0, z-1), north = Mathf.Min(BedSamples-1, z+1);
                    texels[i] = new Color(heights[i],
                        (heights[z*BedSamples+east] - heights[z*BedSamples+west]) / ((east-west)*dx),
                        (heights[north*BedSamples+x] - heights[south*BedSamples+x]) / ((north-south)*dz), 1f);
                }
            }
            contactMap = new Texture2D(BedSamples, BedSamples, TextureFormat.RGBAHalf, false, true)
                {name = "Kraken shelf contact", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear};
            contactMap.SetPixels(texels);
            contactMap.Apply(false, true);
            block.SetTexture(ContactBed, contactMap);
            block.SetVector(ContactWindow, new Vector4(bounds.min.x - .5f*dx, bounds.min.z - .5f*dz,
                1f/(dx*BedSamples), 1f/(dz*BedSamples)));
            block.SetVector(ContactPlane, new Vector4(plane, 1, 0, 0));
            foreach (var s in articulated)
            {
                var limits = s.renderer.sharedMesh.bounds;
                var delta = s.renderer.transform.InverseTransformVector(Vector3.up);
                var expanded = limits;
                expanded.Encapsulate(new Bounds(limits.center + low*delta, limits.size));
                expanded.Encapsulate(new Bounds(limits.center + high*delta, limits.size));
                expanded.Expand(3f);
                s.renderer.localBounds = expanded;
            }
        }

        void ClearShelfContact()
        {
            if (block != null) block.SetVector(ContactPlane, Vector4.zero);
            if (contactMap) Destroy(contactMap);
            contactMap = null;
            sampledReef = null;
            sampledBed = null;
        }
    }
}
