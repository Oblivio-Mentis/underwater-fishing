using System.Collections.Generic;
using UnityEngine;

namespace Raid.Editor
{
    // Integrate nearby, facing pieces of fabric and hardware in the bind pose. The
    // result travels in the unused green paint channel as the fingers and sleeves bend.
    static class ExpeditionSuitOcclusion
    {
        struct Patch
        {
            public Vector3 centre, normal;
            public float area;
        }

        public static void Bake(Mesh mesh, Vector3[] vertices, int[] indices, Color32[] colors, float reach)
        {
            var normals = mesh.normals;
            if (normals.Length != vertices.Length || reach <= 0) return;
            float limit = reach * reach;
            var cells = new Dictionary<Vector3Int, List<Patch>>();
            Vector3Int Cell(Vector3 p) => Vector3Int.FloorToInt(p / reach);
            for (int k = 0; k < indices.Length; k += 3)
            {
                Vector3 a = vertices[indices[k]], b = vertices[indices[k + 1]], c = vertices[indices[k + 2]];
                var cross = Vector3.Cross(b - a, c - a);
                float twiceArea = cross.magnitude;
                if (twiceArea < limit * .00001f) continue;
                var centre = (a + b + c) / 3;
                var key = Cell(centre);
                if (!cells.TryGetValue(key, out var list)) cells.Add(key, list = new List<Patch>());
                list.Add(new Patch { centre = centre, normal = cross / twiceArea, area = twiceArea * .5f });
            }
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = vertices[i];
                var n = normals[i].normalized;
                var cell = Cell(p);
                float cover = 0;
                for (int z = -1; z <= 1; z++)
                for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                {
                    if (!cells.TryGetValue(cell + new Vector3Int(x, y, z), out var patches)) continue;
                    foreach (var patch in patches)
                    {
                        Vector3 ray = patch.centre - p;
                        float distanceSq = ray.sqrMagnitude;
                        if (distanceSq >= limit || distanceSq < .000002f * limit) continue;
                        float projected = Vector3.Dot(n, ray);
                        if (projected <= 0) continue;
                        // The solid angle saturates near large faces. A soft radius keeps
                        // a wrist seal local instead of darkening the entire forearm.
                        float facing = Mathf.Abs(Vector3.Dot(patch.normal, ray));
                        float envelope = 1f - distanceSq / limit;
                        cover += projected * facing / distanceSq * patch.area /
                            (Mathf.PI * distanceSq + patch.area) * envelope * envelope;
                    }
                }
                colors[i].g = (byte)Mathf.RoundToInt(255f * (1f - Mathf.Exp(-1.65f * cover)));
            }
        }
    }
}
