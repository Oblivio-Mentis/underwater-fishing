using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    // Bakes the inboard frame, pressure tunnel and outboard flange onto the same aperture.
    // The existing laminated panes keep their original interaction colliders and materials.
    public static class ServiceDeckGlazing
    {
        const string Base = "Assets/_Game/Nereid/ShipRebuild";
        const string Folder = Base + "/Meshes/Service deck glazing";
        const string GroupName = "Service deck window casings";

        public static void Apply(Transform ship)
        {
            if (!ship) throw new ArgumentNullException(nameof(ship));
            if (!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder(Base + "/Meshes", "Service deck glazing");

            RemoveBoardingHeader(ship);
            // The navigation lock now opens through the stern. Its former docking portal was still
            // standing outside the research windows, with two approach lights and a crash rail.
            var formerPort = ship.Find("NEREID_Rebuilt/PressureHull/Nereid pressure works");
            Disable(formerPort.Find("Industrial exterior refit/Starboard docking portal"));
            Disable(formerPort.Find("Wet lock and lifting equipment/Starboard lock crash frame"));
            var old = ship.Find(GroupName);
            if (old) Object.DestroyImmediate(old.gameObject);
            var group = new GameObject(GroupName).transform;
            group.SetParent(ship, false);
            var finish = new Palette();

            foreach (Transform piece in ship.Find("Watch deck revision/Pressure glazing"))
            {
                float z = ship.InverseTransformPoint(piece.position).z;
                if (z < -16.14f || z > 4.50f || piece.name == "Laminated pressure pane") continue;
                if (piece.name == "Pressure mullion" || piece.name == "Welded sill")
                    Disable(piece);
            }

            foreach (var side in new[] {-1, 1})
            {
                string hand = side < 0 ? "Port" : "Starboard";
                var oldSeats = ship.Find("Fitted pressure boundaries");
                Disable(oldSeats.Find(hand + " process window return"));
                Disable(oldSeats.Find(hand + " observation window return"));

                MakeBay(group, finish, hand + " service glazing", side,
                    new[] {-16.115f, -12.110f, -8.103f}, new[] {-15.865f, -12.110f, -8.219f},
                    3.65f, .31f, 2.67f, 2.68f, true);
                MakeBay(group, finish, hand + " observation glazing", side,
                    new[] {-8.101f, -3.900f, .300f, 4.497f}, new[] {-8.083f, -3.90f, .30f, 4.473f},
                    4.50f, .24f, 4.31f, 3.80f, false);
            }
        }

        static void Disable(Transform piece)
        {
            if (!piece) throw new InvalidOperationException("Missing original window assembly.");
            piece.gameObject.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(piece.gameObject);
        }

        static void RemoveBoardingHeader(Transform ship)
        {
            // The former side boarding door had an enamel slab on only half of one side.
            // Its other submeshes are the actual room ceiling, light brackets and crossbeams.
            var canopy = ship.Find("NEREID_Rebuilt/AftTransfer/Overhead chain and pump services").GetComponent<MeshFilter>();
            var source = AssetDatabase.LoadAssetAtPath<Mesh>(Base + "/Meshes/AftTransfer_Overhead chain and pump services.asset");
            if (!source) throw new InvalidOperationException("Missing process deck canopy mesh.");
            Matrix4x4 toShip = ship.worldToLocalMatrix * canopy.transform.localToWorldMatrix;
            var pts = Array.ConvertAll(source.vertices, v => toShip.MultiplyPoint3x4(v));
            bool Apron(int index)
            {
                var p = pts[index];
                return p.x >= 5.819f && p.y >= 2.27f && p.y <= 3.65f &&
                    p.z >= -15.92f && p.z <= -12.04f;
            }
            var fitted = Object.Instantiate(source);
            int removed = 0;
            for (int sub = 0; sub < fitted.subMeshCount; sub++)
            {
                var triangles = source.GetTriangles(sub);
                var kept = new List<int>(triangles.Length);
                for (int j = 0; j < triangles.Length; j += 3)
                {
                    if (Apron(triangles[j]) && Apron(triangles[j+1]) && Apron(triangles[j+2])) { removed++; continue; }
                    kept.Add(triangles[j]); kept.Add(triangles[j+1]); kept.Add(triangles[j+2]);
                }
                fitted.SetTriangles(kept, sub, false);
            }
            if (removed == 0) throw new InvalidOperationException("Boarding header no longer matches the original moulding.");
            fitted.name = "Service room overhead beams and ceiling";
            string path = Folder + "/Service room overhead beams and ceiling.asset";
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved) { EditorUtility.CopySerialized(fitted, saved); Object.DestroyImmediate(fitted); }
            else { AssetDatabase.CreateAsset(fitted, path); saved = fitted; }
            canopy.sharedMesh = saved;
            PrefabUtility.RecordPrefabInstancePropertyModifications(canopy);
            foreach (var collider in canopy.GetComponents<MeshCollider>())
            {
                if (collider.sharedMesh != source) continue;
                collider.sharedMesh = saved;
                PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
            }
        }

        sealed class Palette
        {
            static Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>(Base + "/Materials/" + name + ".mat")
                ?? throw new InvalidOperationException("Missing window material " + name);
            public readonly Material steel = Mat("Atlantic blue pressure steel"), cast = Mat("Graphite forged frames"),
                enamel = Mat("Petrol marine enamel"), edge = Mat("Machined titanium"), seal = Mat("Reinforced hose rubber"),
                deck = Mat("Matte graphite deck"), mark = Mat("Rescue ochre");
        }

        // Coordinates of the window band on the lofted ocean shell, in vessel space.
        static float ShellWidth(float z)
        {
            float[] stations = {-17.1f, -13f, -7.4f, -1f, 4.4f, 8.05f};
            float[] widths = {6.78f, 6.92f, 7.10f, 7.13f, 7.02f, 6.64f};
            int i = 0;
            while (i < stations.Length - 2 && z > stations[i+1]) i++;
            return Mathf.Lerp(widths[i], widths[i+1], Mathf.InverseLerp(stations[i], stations[i+1], z));
        }

        static float Shell(float z, float y)
        {
            // Each authored vertical panel has two straight facets between its horizontal stations.
            float half = Mathf.Clamp01((y+.31f)/4.17f);
            return ShellWidth(z) * (1f + .026f * (1f - Mathf.Abs(half*2f - 1f)));
        }

        static Vector2[] Outline(float za, float zb, float low, float high, float cut)
        {
            return new[] {new Vector2(za+cut,low), new(zb-cut,low), new(zb,low+cut), new(zb,high-cut),
                new(zb-cut,high), new(za+cut,high), new(za,high-cut), new(za,low+cut)};
        }

        static void MakeBay(Transform group, Palette mat, string name, int side, float[] inner, float[] outer,
            float ceiling, float sill, float head, float outsideHead, bool service)
        {
            var mesh = new OceanEnvelopeMesh(group, name, new(side*6f, head*.5f, (inner[0]+inner[^1])*.5f));
            var hardware = new ShipSectionMesh(group, Vector3.zero, name + " fasteners and ribs", mesh.node.localPosition);
            Vector3 axis = side*Vector3.right;
            Vector3[] Plane(Vector2[] outline, Func<float,float,float> depth)
                => Array.ConvertAll(outline, v => new Vector3(side*depth(v.x,v.y),v.y,v.x));
            void Join(Vector3[] from, Vector3[] to, Material m, Vector3 facing, bool reveal = false)
            {
                for (int i = 0; i < 8; i++)
                {
                    int j = (i + 1) % 8;
                    var tangent = from[j]-from[i];
                    var inward = new Vector3(0, tangent.z, -tangent.y).normalized;
                    mesh.Quad(m, from[i], from[j], to[j], to[i], reveal ? inward : facing);
                }
            }

            for (int k = 0; k < inner.Length-1; k++)
            {
                float a = inner[k], b = inner[k+1], oa = outer[k], ob = outer[k+1];
                var plate = Plane(Outline(a,b,-.035f,ceiling+.017f,.008f), (z,y)=>5.905f);
                var flange = Plane(Outline(a+.052f,b-.052f,sill-.115f,head+.11f,.22f), (z,y)=>5.855f);
                var bevel = Plane(Outline(a+.088f,b-.088f,sill-.078f,head+.073f,.198f), (z,y)=>5.806f);
                var shoulder = Plane(Outline(a+.118f,b-.118f,sill-.05f,head+.045f,.177f), (z,y)=>5.811f);
                var key = Plane(Outline(a+.150f,b-.150f,sill-.018f,head+.014f,.163f), (z,y)=>5.846f);
                var glassSeat = Plane(Outline(a+.152f,b-.152f,sill,head,.151f), (z,y)=>5.966f);
                Join(plate, flange, mat.steel, -axis);
                Join(flange, bevel, mat.cast, -axis);
                Join(bevel, shoulder, mat.edge, -axis);
                Join(shoulder, key, mat.cast, -axis);
                Join(key, glassSeat, mat.seal, -axis, true);

                var socket = Plane(Outline(oa+.16f, ob-.16f, .30f, outsideHead-.14f, .215f), (z,y)=>Shell(z,y)-.075f);
                var outerLip = Plane(Outline(oa+.124f,ob-.124f,.263f,outsideHead-.102f,.239f), (z,y)=>Shell(z,y)+.095f);
                var outerChamfer = Plane(Outline(oa+.081f,ob-.081f,.221f,outsideHead-.061f,.268f), (z,y)=>Shell(z,y)+.125f);
                var face = Plane(Outline(oa+.013f,ob-.013f,.151f,outsideHead+.018f,.315f), (z,y)=>Shell(z,y)+.120f);
                var toe = Plane(Outline(oa+.003f,ob-.003f,.07f,outsideHead+.091f,.016f), (z,y)=>Shell(z,y)-.042f);
                // A shared mullion carries two shallow shoes, not a bulkhead spanning the penetration.
                // Keep the side-to-side view continuous between the two shoes at a grazing angle.
                for (int i=0; i<8; i++)
                {
                    int j=(i+1)%8;
                    bool atNext=k<inner.Length-2 && i>=1 && i<=3;
                    bool atPrevious=k>0 && i>=5 && i<=7;
                    var tangent=glassSeat[j]-glassSeat[i];
                    var inward=new Vector3(0,tangent.z,-tangent.y).normalized;
                    if (!(atPrevious || atNext))
                    {
                        mesh.Quad(mat.enamel,glassSeat[i],glassSeat[j],socket[j],socket[i],inward);
                        continue;
                    }
                    float innerSeam=atPrevious ? a : b, outerSeam=atPrevious ? oa : ob;
                    void Shoe(float start, float end, Vector3 capNormal)
                    {
                        var p=Vector3.Lerp(glassSeat[i],socket[i],start);
                        var q=Vector3.Lerp(glassSeat[j],socket[j],start);
                        var r=Vector3.Lerp(glassSeat[j],socket[j],end);
                        var s=Vector3.Lerp(glassSeat[i],socket[i],end);
                        mesh.Quad(mat.enamel,p,q,r,s,inward);
                        float z=Mathf.Lerp(innerSeam,outerSeam,end);
                        mesh.Quad(mat.cast,s,r,new Vector3(r.x,r.y,z),new Vector3(s.x,s.y,z),capNormal);
                    }
                    Shoe(0f,.115f,axis);
                    Shoe(1f,.905f,-axis);
                }
                Join(socket, outerLip, mat.seal, axis, true);
                Join(outerLip, outerChamfer, mat.edge, axis);
                Join(outerChamfer, face, mat.cast, axis);
                Join(face, toe, mat.steel, axis);

                // In the retired launch bay the outer bottom of the former hatch is still open.
                // Complete its pressure skin down to the existing keel plating on both sides.
                if (service)
                {
                    float skirtBottom = -.39f;
                    Vector3 Strake(float z, float y) => new(side*(Shell(z,y)+.015f),y,z);
                    mesh.Quad(mat.steel,Strake(oa,skirtBottom),Strake(ob,skirtBottom),
                        Strake(ob,.167f),Strake(oa,.167f),axis);
                    // Splayed ends and a stepped rubbing bar pick up the nose of the neighbouring
                    // machinery fairing. Keep the low service rib below the sightline.
                    float length = ob-oa;
                    Vector2[] rubbing = {
                        new(oa+.09f,-.13f),new(oa+.47f,-.36f),new(oa+length*.66f,-.36f),
                        new(ob-.42f,-.27f),new(ob-.10f,-.12f),new(ob-.30f,-.035f),
                        new(oa+.28f,-.035f)
                    };
                    var bodyRim = Plane(rubbing, (z,y)=>Shell(z,y)+.026f);
                    var blade = Plane(rubbing, (z,y)=>Shell(z,y)+.108f);
                    var center = new Vector3(side*(Shell((oa+ob)*.5f,-.18f)+.116f),-.18f,(oa+ob)*.5f);
                    for (int i=0; i<rubbing.Length; i++)
                    {
                        int j=(i+1)%rubbing.Length;
                        Vector3 radial=(blade[i]+blade[j])*.5f-center;
                        radial.x=0;
                        mesh.Quad(i==5 ? mat.edge : mat.cast,bodyRim[i],bodyRim[j],blade[j],blade[i],radial);
                        mesh.Quad(mat.enamel,blade[i],blade[j],center,center,axis);
                    }
                    for (int h = 0; h < 2; h++)
                    {
                        float z = Mathf.Lerp(a,b,h == 0 ? .19f : .81f);
                        hardware.Box(mat.cast, new(side*5.835f,head+.32f,z),new(.14f,.22f,.43f),bevel:.052f);
                        for (int l = -1; l <= 1; l++)
                            hardware.Box(mat.edge,new(side*5.759f,head+.32f,z+l*.093f),
                                new(.023f,.083f,.019f),bevel:.008f);
                    }
                }

                for (int h = 0; h < 2; h++)
                {
                    float z = h == 0 ? oa+.32f : ob-.32f;
                    foreach (float y in new[] {.21f,outsideHead-.048f})
                    {
                        var p = new Vector3(side*(Shell(z,y)+.128f),y,z);
                        hardware.Tube(mat.edge,p-axis*.028f,p+axis*.022f,.032f,sides:6);
                    }
                }

                // Deck/roof interfaces: removable liner panels support both the inboard fascia and outer lip.
                void Close(float cabinY, float shellY, Vector3 normal, Material m)
                {
                    var p = new Vector3(side*5.89f,cabinY,a);
                    var q = new Vector3(side*5.89f,cabinY,b);
                    var r = new Vector3(side*(Shell(ob,shellY)-.028f),shellY,ob);
                    var s = new Vector3(side*(Shell(oa,shellY)-.028f),shellY,oa);
                    mesh.Quad(m,p,q,r,s,normal);
                    Vector3 offset = -normal * .054f;
                    mesh.Quad(mat.cast,p+offset,q+offset,r+offset,s+offset,-normal);
                }
                Close(-.022f,.119f,Vector3.up,mat.deck);
                Close(ceiling+.023f,outsideHead+.091f,Vector3.down,mat.steel);
            }
            mesh.Save(Folder+"/"+name+".asset",true);
            hardware.Store(Folder+"/"+hardware.node.name+".asset",true);
        }
    }
}
