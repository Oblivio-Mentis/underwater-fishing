#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Raid.World;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Editor
{
    public static class SeabedSalvageAuthoring
    {
        const string Root = "Assets/_Game/World/Salvage/Art";
        const string ResourceRoot = "Assets/_Game/World/Resources/SeabedSalvage";
        static readonly string[] Ids =
        {
            "CH-01 Broken Crab Shell", "CH-02 Shell Cluster", "CH-03 Shed Carapace", "CH-04 Chitin Plates",
            "BM-01 Tangled Kelp", "BM-02 Organic Deposits", "BM-03 Dead Marine Growth", "BM-04 Organic Remains",
            "EL-01 Broken Circuit Board", "EL-02 Damaged Sensor", "EL-03 Electronic Module", "EL-04 Control Panel Fragment",
            "MT-01 Twisted Metal Plates", "MT-02 Broken Pipes", "MT-03 Mechanical Components", "MT-04 Structural Debris"
        };

        [MenuItem("RAID/World/Author seabed salvage assets")]
        public static void AuthorAll()
        {
            EnsureFolder(Root + "/Meshes");
            EnsureFolder(Root + "/Materials");
            EnsureFolder(Root + "/Prefabs");
            EnsureFolder(Root + "/Audio");
            EnsureFolder(ResourceRoot);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var source = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Maps/Materials/Weathered reef stone and coral.mat");
            if (!source) throw new InvalidOperationException("The reef vertex-colour material is missing.");
            string materialPath = Root + "/Materials/Seabed Salvage.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (!material)
            {
                material = new Material(source);
                AssetDatabase.CreateAsset(material, materialPath);
            }
            material.name = "Seabed Salvage";
            material.SetFloat("_ReefRelief", .58f);
            material.SetFloat("_PigmentLightCap", 1.15f);
            material.SetFloat("_Wreck", 0);
            material.SetFloat("_GeneratedShelf", 0);
            material.SetFloat("_CoastRangeGroup", 0);
            material.SetColor("_Tint", Color.white);

            var definition = LoadOrCreate<SeabedSalvageDefinition>(ResourceRoot + "/Definition.asset");
            var tuning = LoadOrCreate<SeabedSalvageTuning>(ResourceRoot + "/Tuning.asset");
            definition.tuning = tuning;
            definition.material = material;
            definition.biomass = Variants(SeabedSalvageResource.Biomass, 4, material);
            definition.chitin = Variants(SeabedSalvageResource.Chitin, 0, material);
            definition.electronics = Variants(SeabedSalvageResource.Electronics, 8, material);
            definition.scrap = Variants(SeabedSalvageResource.Scrap, 12, material);
            EditorUtility.SetDirty(definition);
            EditorUtility.SetDirty(tuning);

            AuthorActor(material);
            AuthorAudio();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log("[WORLD-01] Authored 16 seabed salvage meshes, prefabs, tuning and four collection cues.");
        }

        static SeabedSalvageDefinition.Variant[] Variants(SeabedSalvageResource resource, int first, Material material)
        {
            string folder = Root + "/Prefabs/" + resource;
            EnsureFolder(folder);
            var result = new SeabedSalvageDefinition.Variant[4];
            for (int i = 0; i < 4; i++)
            {
                int index = first + i;
                string id = Ids[index];
                string file = id.Split(' ')[0];
                string meshPath = Root + "/Meshes/" + file + ".asset";
                AssetDatabase.DeleteAsset(meshPath);
                var builder = new MeshBuilder(9109 + index * 137);
                Build(index, builder);
                var mesh = builder.Finish(id, .74f + (index % 4) * .035f);
                AssetDatabase.CreateAsset(mesh, meshPath);
                result[i] = new SeabedSalvageDefinition.Variant { id = id, mesh = mesh };

                string prefabPath = folder + "/" + file + ".prefab";
                var root = new GameObject(id);
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = root.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Object.DestroyImmediate(root);
            }
            return result;
        }

        static void AuthorActor(Material material)
        {
            var root = new GameObject("SeabedSalvageActor", typeof(MeshFilter), typeof(MeshRenderer), typeof(BoxCollider),
                typeof(SeabedSalvageActor));
            root.GetComponent<MeshRenderer>().sharedMaterial = material;
            var shape = root.GetComponent<BoxCollider>();
            shape.center = new Vector3(0, .18f, 0);
            shape.size = new Vector3(.72f, .36f, .62f);
            PrefabUtility.SaveAsPrefabAsset(root, ResourceRoot + "/Actor.prefab");
            Object.DestroyImmediate(root);
        }

        static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var value = AssetDatabase.LoadAssetAtPath<T>(path);
            if (value) return value;
            value = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(value, path);
            return value;
        }

        static void EnsureFolder(string path)
        {
            Directory.CreateDirectory(path);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        static void Build(int index, MeshBuilder g)
        {
            switch (index)
            {
                case 0: BrokenCrab(g); break;
                case 1: ShellCluster(g); break;
                case 2: ShedCarapace(g); break;
                case 3: ChitinPlates(g); break;
                case 4: TangledKelp(g); break;
                case 5: OrganicDeposits(g); break;
                case 6: DeadGrowth(g); break;
                case 7: OrganicRemains(g); break;
                case 8: CircuitBoard(g); break;
                case 9: DamagedSensor(g); break;
                case 10: ElectronicModule(g); break;
                case 11: ControlPanel(g); break;
                case 12: TwistedPlates(g); break;
                case 13: BrokenPipes(g); break;
                case 14: MechanicalComponents(g); break;
                default: StructuralDebris(g); break;
            }
        }

        static readonly Color Shell = new(.42f, .43f, .38f), Pearl = new(.57f, .61f, .57f), ShellDark = new(.25f, .28f, .27f);
        static readonly Color Kelp = new(.12f, .25f, .20f), KelpLight = new(.20f, .32f, .26f), Organic = new(.16f, .29f, .27f);
        static readonly Color Metal = new(.25f, .30f, .32f), MetalLight = new(.36f, .40f, .40f), Graphite = new(.105f, .14f, .16f);
        static readonly Color Board = new(.11f, .23f, .20f), Indicator = new(.48f, .65f, .67f), Corrosion = new(.25f, .29f, .25f);

        static void BrokenCrab(MeshBuilder g)
        {
            g.Shell(new Vector3(-.08f, .02f, 0), .31f, .22f, 12, Shell, Pearl);
            for (int i = 0; i < 4; i++)
                g.Plate(new Vector3(.18f + i * .045f, .025f + i * .008f, -.20f + i * .11f), new Vector2(.13f, .085f), .025f,
                    6, Quaternion.Euler(i * 9, i * 43, i * 7), i % 2 == 0 ? Shell : Pearl);
            g.Tube(new[] { new Vector3(-.28f, .04f, -.22f), new Vector3(-.37f, .08f, -.31f), new Vector3(-.29f, .12f, -.39f) },
                new[] { .055f, .045f, .025f }, ShellDark, 7);
            g.Tube(new[] { new Vector3(-.29f, .12f, -.39f), new Vector3(-.20f, .10f, -.36f) }, new[] { .035f, .012f }, Shell, 6);
            for (int i = 0; i < 5; i++)
                g.Shard(new Vector3(g.Range(-.35f, .32f), .018f, g.Range(-.33f, .30f)), g.Range(.035f, .075f), Shell);
        }

        static void ShellCluster(MeshBuilder g)
        {
            g.Shell(new Vector3(-.19f, .015f, -.05f), .25f, -.35f, 10, Shell, Pearl);
            g.Shell(new Vector3(.17f, .035f, .10f), .22f, 1.6f, 9, ShellDark, Shell);
            g.Shell(new Vector3(.10f, .015f, -.22f), .15f, 2.8f, 8, Shell, Pearl);
            for (int i = 0; i < 12; i++)
                g.Shard(new Vector3(g.Range(-.36f, .36f), .012f, g.Range(-.31f, .31f)), g.Range(.025f, .065f), i % 3 == 0 ? Pearl : Shell);
        }

        static void ShedCarapace(MeshBuilder g)
        {
            g.Shell(new Vector3(0, .045f, .03f), .32f, .1f, 12, ShellDark, Shell);
            for (int i = 0; i < 5; i++)
            {
                var at = new Vector3(-.28f + i * .13f, .025f, -.28f - i * .018f);
                g.Tube(new[] { at, at + new Vector3(.07f, .035f, -.08f) }, new[] { .055f - i * .005f, .045f - i * .004f },
                    i % 2 == 0 ? Shell : ShellDark, 7, true);
            }
            for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 3; i++)
                g.Tube(new[] { new Vector3(side * .15f, .04f, -.08f + i * .11f), new Vector3(side * .34f, .025f, -.15f + i * .13f) },
                    new[] { .025f, .012f }, ShellDark, 5);
        }

        static void ChitinPlates(MeshBuilder g)
        {
            for (int i = 0; i < 9; i++)
                g.Plate(new Vector3(g.Range(-.28f, .28f), .018f + i * .009f, g.Range(-.25f, .25f)),
                    new Vector2(g.Range(.12f, .25f), g.Range(.08f, .17f)), g.Range(.018f, .035f), 5 + i % 3,
                    Quaternion.Euler(g.Range(-14, 14), g.Range(0, 360), g.Range(-12, 12)), i % 3 == 0 ? Pearl : Shell);
            for (int i = 0; i < 9; i++)
                g.Shard(new Vector3(g.Range(-.36f, .36f), .01f, g.Range(-.32f, .32f)), g.Range(.035f, .08f), ShellDark);
        }

        static void TangledKelp(MeshBuilder g)
        {
            for (int i = 0; i < 11; i++)
                g.Blade(new Vector3(g.Range(-.22f, .22f), .015f, g.Range(-.20f, .20f)), g.Range(.22f, .43f), g.Range(.055f, .105f),
                    g.Range(0, 360), g.Range(.08f, .24f), i % 3 == 0 ? KelpLight : Kelp);
            for (int i = 0; i < 4; i++)
            {
                float yaw = i * 1.7f;
                g.Tube(new[]
                {
                    new Vector3(Mathf.Cos(yaw) * .25f, .025f, Mathf.Sin(yaw) * .22f),
                    new Vector3(-Mathf.Sin(yaw) * .18f, .08f, Mathf.Cos(yaw) * .19f),
                    new Vector3(-Mathf.Cos(yaw) * .22f, .035f, -Mathf.Sin(yaw) * .20f)
                }, new[] { .018f, .025f, .012f }, KelpLight, 6);
            }
        }

        static void OrganicDeposits(MeshBuilder g)
        {
            for (int i = 0; i < 6; i++)
                g.Ellipsoid(new Vector3(g.Range(-.23f, .23f), .07f + i * .018f, g.Range(-.21f, .21f)),
                    new Vector3(g.Range(.10f, .18f), g.Range(.07f, .15f), g.Range(.09f, .17f)),
                    Quaternion.Euler(g.Range(-15, 15), g.Range(0, 360), 0), i % 2 == 0 ? Organic : Kelp, 7, 4);
            for (int i = 0; i < 5; i++)
                g.Plate(new Vector3(g.Range(-.28f, .28f), .015f, g.Range(-.26f, .26f)), new Vector2(.13f, .09f), .025f,
                    6, Quaternion.Euler(0, g.Range(0, 360), 0), KelpLight);
        }

        static void DeadGrowth(MeshBuilder g)
        {
            for (int i = 0; i < 9; i++)
            {
                var root = new Vector3(g.Range(-.25f, .25f), .01f, g.Range(-.22f, .22f));
                var tip = root + new Vector3(g.Range(-.16f, .16f), g.Range(.12f, .34f), g.Range(-.15f, .15f));
                g.Tube(new[] { root, Vector3.Lerp(root, tip, .55f) + new Vector3(.025f, 0, -.02f), tip },
                    new[] { .025f, .020f, .009f }, i % 2 == 0 ? Kelp : KelpLight, 6);
            }
            for (int i = 0; i < 5; i++)
                g.Blade(new Vector3(g.Range(-.25f, .25f), .015f, g.Range(-.22f, .22f)), g.Range(.18f, .30f), .07f,
                    g.Range(0, 360), .19f, Kelp);
            for (int i = 0; i < 4; i++)
                g.Ellipsoid(new Vector3(g.Range(-.25f, .25f), .035f, g.Range(-.22f, .22f)), new Vector3(.08f, .04f, .07f),
                    Quaternion.identity, Organic, 6, 3);
        }

        static void OrganicRemains(MeshBuilder g)
        {
            for (int i = 0; i < 4; i++)
                g.Ellipsoid(new Vector3(-.20f + i * .13f, .055f + (i % 2) * .025f, g.Range(-.13f, .13f)),
                    new Vector3(.14f, .08f + i * .012f, .11f), Quaternion.Euler(0, i * 47, i * 9), Organic, 7, 4);
            for (int i = 0; i < 8; i++)
            {
                var root = new Vector3(g.Range(-.25f, .25f), .025f, g.Range(-.20f, .20f));
                g.Tube(new[] { root, root + new Vector3(g.Range(-.14f, .14f), .07f, g.Range(-.14f, .14f)),
                    root + new Vector3(g.Range(-.22f, .22f), .035f, g.Range(-.22f, .22f)) },
                    new[] { .018f, .014f, .004f }, i % 2 == 0 ? KelpLight : Kelp, 5);
            }
        }

        static void CircuitBoard(MeshBuilder g)
        {
            g.Plate(Vector3.zero, new Vector2(.58f, .40f), .025f, 7, Quaternion.Euler(0, 12, 0), Board);
            for (int i = 0; i < 10; i++)
                g.Box(new Vector3(g.Range(-.22f, .22f), .045f, g.Range(-.14f, .14f)),
                    new Vector3(g.Range(.035f, .09f), g.Range(.025f, .07f), g.Range(.03f, .07f)),
                    Quaternion.Euler(0, i * 31, 0), i % 4 == 0 ? Metal : Graphite);
            for (int i = 0; i < 7; i++)
            {
                var at = new Vector3(-.25f + i * .075f, .03f, -.17f);
                g.Tube(new[] { at, at + new Vector3(.025f, .07f, -.09f), at + new Vector3(.06f, .025f, -.17f) },
                    new[] { .008f, .008f, .004f }, i % 2 == 0 ? MetalLight : Graphite, 5);
            }
            for (int i = 0; i < 6; i++)
                g.Box(new Vector3(-.22f + i * .085f, .035f, .15f), new Vector3(.025f, .035f, .05f), Quaternion.identity, MetalLight);
            g.Shard(new Vector3(.30f, .015f, .15f), .09f, Board);
        }

        static void DamagedSensor(MeshBuilder g)
        {
            g.Box(new Vector3(-.08f, .10f, 0), new Vector3(.34f, .18f, .28f), Quaternion.Euler(0, -14, 0), Graphite);
            g.Tube(new[] { new Vector3(.08f, .12f, 0), new Vector3(.23f, .13f, 0) }, new[] { .14f, .12f }, Metal, 9, true);
            g.Tube(new[] { new Vector3(.225f, .13f, 0), new Vector3(.235f, .13f, 0) }, new[] { .088f, .065f }, Indicator, 9, true);
            g.Shard(new Vector3(.24f, .06f, .10f), .07f, Indicator);
            g.Tube(new[] { new Vector3(-.24f, .08f, -.05f), new Vector3(-.36f, .04f, -.14f), new Vector3(-.29f, .02f, -.29f) },
                new[] { .025f, .018f, .009f }, Graphite, 7);
            for (int i = 0; i < 5; i++)
                g.Plate(new Vector3(g.Range(-.31f, .28f), .015f, g.Range(-.25f, .25f)), new Vector2(.10f, .07f), .018f,
                    5, Quaternion.Euler(0, g.Range(0, 360), 0), Metal);
        }

        static void ElectronicModule(MeshBuilder g)
        {
            g.Plate(new Vector3(0, .015f, 0), new Vector2(.52f, .40f), .035f, 6, Quaternion.identity, Graphite);
            for (int side = -1; side <= 1; side += 2)
            {
                g.Box(new Vector3(side * .25f, .09f, 0), new Vector3(.035f, .16f, .40f), Quaternion.identity, Metal);
                g.Box(new Vector3(0, .075f, side * .19f), new Vector3(.48f, .12f, .025f), Quaternion.identity, Metal);
            }
            for (int i = 0; i < 3; i++)
            {
                g.Plate(new Vector3(-.12f + i * .12f, .07f + i * .025f, 0), new Vector2(.10f, .28f), .018f, 6,
                    Quaternion.Euler(0, 0, -12 + i * 11), Board);
                for (int j = 0; j < 3; j++)
                    g.Box(new Vector3(-.12f + i * .12f, .10f + i * .025f, -.09f + j * .08f),
                        new Vector3(.055f, .035f, .035f), Quaternion.identity, Graphite);
            }
            for (int i = 0; i < 5; i++)
                g.Tube(new[] { new Vector3(-.20f + i * .08f, .10f, -.12f), new Vector3(-.16f + i * .07f, .18f, .02f),
                    new Vector3(-.20f + i * .09f, .06f, .19f) }, new[] { .008f, .008f, .004f }, i == 0 ? Indicator : MetalLight, 5);
            g.Plate(new Vector3(.29f, .035f, -.19f), new Vector2(.18f, .14f), .025f, 5, Quaternion.Euler(11, 23, 18), Metal);
        }

        static void ControlPanel(MeshBuilder g)
        {
            g.Plate(new Vector3(0, .035f, 0), new Vector2(.54f, .38f), .055f, 7, Quaternion.Euler(4, -9, 3), Metal);
            for (int i = 0; i < 8; i++)
            {
                var at = new Vector3(-.18f + (i % 4) * .10f, .08f, -.09f + (i / 4) * .10f);
                g.Tube(new[] { at, at + Vector3.up * .025f }, new[] { .025f, .022f }, i == 6 ? Indicator : Graphite, 7);
            }
            g.Box(new Vector3(.15f, .075f, .09f), new Vector3(.14f, .025f, .08f), Quaternion.identity, Graphite);
            g.Shard(new Vector3(.16f, .092f, .09f), .045f, Indicator);
            for (int i = 0; i < 7; i++)
                g.Plate(new Vector3(g.Range(-.32f, .32f), .012f, g.Range(-.26f, .26f)), new Vector2(.08f, .06f), .02f,
                    5, Quaternion.Euler(0, g.Range(0, 360), 0), i % 2 == 0 ? Metal : Graphite);
            g.Tube(new[] { new Vector3(-.22f, .04f, -.12f), new Vector3(-.35f, .03f, -.21f), new Vector3(-.28f, .015f, -.30f) },
                new[] { .012f, .009f, .004f }, Graphite, 5);
        }

        static void TwistedPlates(MeshBuilder g)
        {
            for (int i = 0; i < 6; i++)
                g.Plate(new Vector3(g.Range(-.20f, .20f), .025f + i * .025f, g.Range(-.18f, .18f)),
                    new Vector2(g.Range(.22f, .38f), g.Range(.12f, .24f)), .022f, 5 + i % 3,
                    Quaternion.Euler(g.Range(-18, 18), g.Range(0, 360), g.Range(-18, 18)), i % 3 == 0 ? Corrosion : Metal);
            for (int i = 0; i < 8; i++)
                g.Shard(new Vector3(g.Range(-.34f, .34f), .012f, g.Range(-.30f, .30f)), g.Range(.035f, .08f), MetalLight);
            g.Tube(new[] { new Vector3(-.28f, .05f, -.22f), new Vector3(-.08f, .07f, -.28f) }, new[] { .055f, .045f }, Metal, 8, true);
        }

        static void BrokenPipes(MeshBuilder g)
        {
            g.Tube(new[] { new Vector3(-.30f, .075f, -.14f), new Vector3(.04f, .09f, -.08f) }, new[] { .075f, .065f }, Metal, 9, true);
            g.Tube(new[] { new Vector3(-.10f, .06f, .18f), new Vector3(.22f, .11f, .24f) }, new[] { .055f, .07f }, Corrosion, 8, true);
            g.Tube(new[] { new Vector3(.17f, .05f, -.26f), new Vector3(.31f, .06f, -.06f) }, new[] { .045f, .04f }, MetalLight, 7, true);
            g.Tube(new[] { new Vector3(-.04f, .09f, -.08f), new Vector3(.02f, .09f, -.07f) }, new[] { .10f, .10f }, Graphite, 8, true);
            for (int i = 0; i < 5; i++)
                g.Plate(new Vector3(g.Range(-.28f, .28f), .015f, g.Range(-.28f, .28f)), new Vector2(.10f, .06f), .025f,
                    6, Quaternion.Euler(0, g.Range(0, 360), 0), Metal);
            for (int i = 0; i < 4; i++)
                g.Tube(new[] { new Vector3(-.25f + i * .15f, .025f, .30f), new Vector3(-.22f + i * .15f, .025f, .30f) },
                    new[] { .025f, .025f }, MetalLight, 6);
        }

        static void MechanicalComponents(MeshBuilder g)
        {
            g.Gear(new Vector3(-.12f, .065f, 0), .23f, .10f, 10, Metal);
            g.Box(new Vector3(.19f, .08f, -.05f), new Vector3(.24f, .14f, .30f), Quaternion.Euler(0, 18, 0), Graphite);
            g.Plate(new Vector3(.20f, .16f, -.04f), new Vector2(.19f, .23f), .025f, 6, Quaternion.Euler(12, 18, 9), Corrosion);
            for (int i = 0; i < 7; i++)
            {
                float angle = i * Mathf.PI * 2 / 7;
                g.Tube(new[] { new Vector3(Mathf.Cos(angle) * .29f, .03f, Mathf.Sin(angle) * .25f),
                    new Vector3(Mathf.Cos(angle) * .29f + .035f, .03f, Mathf.Sin(angle) * .25f) }, new[] { .028f, .028f }, MetalLight, 6);
            }
            for (int i = 0; i < 5; i++)
                g.Shard(new Vector3(g.Range(-.32f, .32f), .015f, g.Range(-.28f, .28f)), g.Range(.04f, .075f), Metal);
        }

        static void StructuralDebris(MeshBuilder g)
        {
            for (int i = 0; i < 4; i++)
            {
                var a = new Vector3(-.30f + i * .13f, .035f, -.25f + i * .10f);
                var b = a + new Vector3(.26f, .08f + i * .02f, .16f);
                g.Tube(new[] { a, b }, new[] { .035f, .028f }, i % 2 == 0 ? Metal : Corrosion, 5);
            }
            for (int i = 0; i < 5; i++)
                g.Box(new Vector3(g.Range(-.25f, .25f), .035f + i * .012f, g.Range(-.22f, .22f)),
                    new Vector3(.28f, .035f, .055f), Quaternion.Euler(g.Range(-9, 9), g.Range(0, 360), g.Range(-8, 8)), Metal);
            for (int i = 0; i < 12; i++)
                g.Shard(new Vector3(g.Range(-.35f, .35f), .012f, g.Range(-.30f, .30f)), g.Range(.035f, .075f), MetalLight);
            g.Plate(new Vector3(.23f, .04f, -.20f), new Vector2(.18f, .12f), .025f, 5, Quaternion.Euler(12, 32, 7), Graphite);
        }

        sealed class MeshBuilder
        {
            readonly List<Vector3> vertices = new();
            readonly List<Color> colours = new();
            readonly List<int> triangles = new();
            readonly System.Random random;
            public MeshBuilder(int seed) => random = new System.Random(seed);
            public float Range(float min, float max) => min + (max - min) * (float)random.NextDouble();

            void Face(Vector3 a, Vector3 b, Vector3 c, Color colour)
            {
                int first = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                colours.Add(colour * .94f); colours.Add(colour); colours.Add(colour * 1.035f);
                triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
            }
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color colour) { Face(a, b, c, colour); Face(a, c, d, colour); }
            void Side(Vector3 centre, Vector3 u, Vector3 v, Color colour) =>
                Quad(centre - u - v, centre - u + v, centre + u + v, centre + u - v, colour);

            public void Box(Vector3 centre, Vector3 size, Quaternion rotation, Color colour)
            {
                var x = rotation * Vector3.right * size.x * .5f;
                var y = rotation * Vector3.up * size.y * .5f;
                var z = rotation * Vector3.forward * size.z * .5f;
                Side(centre + y, x, z, colour * 1.06f); Side(centre - y, z, x, colour * .62f);
                Side(centre + x, z, y, colour * .92f); Side(centre - x, y, z, colour * .86f);
                Side(centre + z, y, x, colour * .97f); Side(centre - z, x, y, colour * .81f);
            }

            public void Plate(Vector3 centre, Vector2 size, float height, int sides, Quaternion rotation, Color colour)
            {
                var bottom = new Vector3[sides];
                var top = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * Mathf.PI * 2 / sides;
                    float irregular = Range(.80f, 1.14f);
                    var local = new Vector3(Mathf.Cos(angle) * size.x * .5f * irregular, 0,
                        Mathf.Sin(angle) * size.y * .5f * irregular);
                    bottom[i] = centre + rotation * (local + Vector3.down * height * .5f);
                    top[i] = centre + rotation * (local + Vector3.up * (height * .5f + Range(-.006f, .006f)));
                }
                for (int i = 0; i < sides; i++)
                {
                    int next = (i + 1) % sides;
                    Quad(bottom[i], top[i], top[next], bottom[next], colour * Range(.76f, 1.03f));
                    Face(centre + rotation * Vector3.up * height * .5f, top[next], top[i], colour * 1.08f);
                    Face(centre + rotation * Vector3.down * height * .5f, bottom[i], bottom[next], colour * .65f);
                }
            }

            public void Tube(Vector3[] path, float[] radii, Color colour, int sides = 8, bool hollow = false)
            {
                int start = vertices.Count;
                Vector3 axis = Vector3.zero;
                for (int i = 0; i < path.Length; i++)
                {
                    var tangent = (path[Mathf.Min(i + 1, path.Length - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
                    if (i == 0) axis = Mathf.Abs(Vector3.Dot(tangent, Vector3.up)) > .9f ? Vector3.right : Vector3.Cross(tangent, Vector3.up).normalized;
                    axis = Vector3.ProjectOnPlane(axis, tangent).normalized;
                    var other = Vector3.Cross(tangent, axis);
                    for (int j = 0; j < sides; j++)
                    {
                        float angle = j * Mathf.PI * 2 / sides;
                        Add(path[i] + radii[i] * (axis * Mathf.Cos(angle) + other * Mathf.Sin(angle)), colour * (.90f + .10f * Mathf.Sin(angle + .8f)));
                    }
                    if (i == 0) continue;
                    for (int j = 0; j < sides; j++)
                    {
                        int a = start + (i - 1) * sides + j, b = start + (i - 1) * sides + (j + 1) % sides;
                        int q = vertices.Count;
                        vertices.Add(vertices[a]); vertices.Add(vertices[b]); vertices.Add(vertices[b + sides]); vertices.Add(vertices[a + sides]);
                        for (int k = 0; k < 4; k++) colours.Add(colour);
                        triangles.Add(q); triangles.Add(q + 1); triangles.Add(q + 2);
                        triangles.Add(q); triangles.Add(q + 2); triangles.Add(q + 3);
                    }
                }
                if (hollow)
                {
                    for (int end = 0; end < 2; end++)
                    {
                        int ring = end == 0 ? 0 : (path.Length - 1) * sides;
                        var centre = path[end == 0 ? 0 : path.Length - 1];
                        var inward = end == 0 ? (path[1] - path[0]).normalized : (path[path.Length - 2] - path[path.Length - 1]).normalized;
                        for (int j = 0; j < sides; j++)
                        {
                            int a = start + ring + j, b = start + ring + (j + 1) % sides;
                            var innerA = vertices[a] * .68f + centre * .32f + inward * .018f;
                            var innerB = vertices[b] * .68f + centre * .32f + inward * .018f;
                            Quad(vertices[a], vertices[b], innerB, innerA, colour * .62f);
                            Quad(innerA, innerB, innerB + inward * .07f, innerA + inward * .07f, colour * .42f);
                        }
                    }
                    return;
                }
                int cap = Add(path[0], colour), endCap = Add(path[path.Length - 1], colour);
                for (int j = 0; j < sides; j++)
                {
                    int a = start + j, b = start + (j + 1) % sides, extension = (path.Length - 1) * sides;
                    int q = vertices.Count;
                    vertices.Add(vertices[cap]); vertices.Add(vertices[b]); vertices.Add(vertices[a]);
                    colours.Add(colour); colours.Add(colour); colours.Add(colour);
                    triangles.Add(q); triangles.Add(q + 1); triangles.Add(q + 2);
                    q = vertices.Count;
                    vertices.Add(vertices[endCap]); vertices.Add(vertices[a + extension]); vertices.Add(vertices[b + extension]);
                    colours.Add(colour); colours.Add(colour); colours.Add(colour);
                    triangles.Add(q); triangles.Add(q + 1); triangles.Add(q + 2);
                }
            }

            int Add(Vector3 point, Color colour)
            {
                vertices.Add(point); colours.Add(colour); return vertices.Count - 1;
            }

            public void Ellipsoid(Vector3 centre, Vector3 radii, Quaternion rotation, Color colour, int sides, int rings)
            {
                var points = new Vector3[rings, sides];
                for (int k = 0; k < rings; k++)
                {
                    float latitude = -Mathf.PI * .5f + Mathf.PI * (k + 1) / (rings + 1);
                    for (int i = 0; i < sides; i++)
                    {
                        float angle = i * Mathf.PI * 2 / sides;
                        float irregular = Range(.88f, 1.12f);
                        points[k, i] = centre + rotation * Vector3.Scale(new Vector3(Mathf.Cos(latitude) * Mathf.Cos(angle),
                            Mathf.Sin(latitude), Mathf.Cos(latitude) * Mathf.Sin(angle)) * irregular, radii);
                    }
                }
                var low = centre + rotation * Vector3.down * radii.y;
                var high = centre + rotation * Vector3.up * radii.y;
                for (int i = 0; i < sides; i++)
                {
                    int next = (i + 1) % sides;
                    Face(low, points[0, next], points[0, i], colour * .75f);
                    Face(high, points[rings - 1, i], points[rings - 1, next], colour * 1.08f);
                }
                for (int k = 1; k < rings; k++)
                for (int i = 0; i < sides; i++)
                {
                    int next = (i + 1) % sides;
                    Quad(points[k - 1, i], points[k, i], points[k, next], points[k - 1, next], colour * Range(.84f, 1.06f));
                }
            }

            public void Shell(Vector3 root, float radius, float yaw, int ribs, Color outer, Color inner)
            {
                var rotation = Quaternion.Euler(0, yaw * Mathf.Rad2Deg, 0);
                const int arc = 6;
                for (int r = 0; r < ribs; r++)
                for (int a = 0; a < arc; a++)
                {
                    float t0 = r / (float)ribs, t1 = (r + 1) / (float)ribs;
                    float a0 = Mathf.PI * a / arc, a1 = Mathf.PI * (a + 1) / arc;
                    Vector3 Point(float t, float angle)
                    {
                        float ridge = 1 + .06f * Mathf.Cos(t * ribs * 5.2f);
                        return root + rotation * new Vector3(Mathf.Cos(angle) * radius * t * ridge,
                            Mathf.Pow(t, 1.7f) * radius * .43f, Mathf.Sin(angle) * radius * t * ridge);
                    }
                    Quad(Point(t0, a0), Point(t1, a0), Point(t1, a1), Point(t0, a1), Color.Lerp(outer, inner, t0 * .45f));
                }
                for (int i = 0; i < ribs; i += 2)
                {
                    float angle = Mathf.PI * i / Mathf.Max(1, ribs - 1);
                    var at = root + rotation * new Vector3(Mathf.Cos(angle) * radius, radius * .43f, Mathf.Sin(angle) * radius);
                    Shard(at, radius * .10f, outer);
                }
            }

            public void Blade(Vector3 root, float length, float width, float yaw, float bend, Color colour)
            {
                var forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                var side = Vector3.Cross(Vector3.up, forward);
                var sections = new Vector3[7, 3];
                for (int i = 0; i <= 6; i++)
                {
                    float t = i / 6f;
                    var mid = root + forward * (length * t) + Vector3.up * (Mathf.Sin(t * Mathf.PI * .72f) * bend)
                        + side * Mathf.Sin(t * 5.4f + yaw) * length * .12f;
                    float w = Mathf.Sin(t * Mathf.PI) * width + .006f;
                    sections[i, 0] = mid - side * w;
                    sections[i, 1] = mid + Vector3.up * w * .20f;
                    sections[i, 2] = mid + side * w;
                    if (i == 0) continue;
                    for (int k = 0; k < 2; k++)
                        Quad(sections[i - 1, k], sections[i, k], sections[i, k + 1], sections[i - 1, k + 1], colour * (.82f + t * .25f));
                }
            }

            public void Shard(Vector3 centre, float size, Color colour)
            {
                var a = centre + new Vector3(-size, 0, -size * .4f);
                var b = centre + new Vector3(size * .7f, .005f, -size * .6f);
                var c = centre + new Vector3(size * .35f, size * .38f, size);
                var d = centre + new Vector3(-size * .2f, -.006f, size * .25f);
                Face(a, b, c, colour); Face(a, c, d, colour * .72f); Face(b, d, c, colour * .88f); Face(a, d, b, colour * .64f);
            }

            public void Gear(Vector3 centre, float radius, float hole, int teeth, Color colour)
            {
                for (int i = 0; i < teeth; i++)
                {
                    float a0 = i * Mathf.PI * 2 / teeth, a1 = (i + .68f) * Mathf.PI * 2 / teeth;
                    float r0 = radius * (i % 2 == 0 ? 1 : .84f), r1 = radius * ((i + 1) % 2 == 0 ? 1 : .84f);
                    var a = centre + new Vector3(Mathf.Cos(a0) * hole, 0, Mathf.Sin(a0) * hole);
                    var b = centre + new Vector3(Mathf.Cos(a0) * r0, 0, Mathf.Sin(a0) * r0);
                    var c = centre + new Vector3(Mathf.Cos(a1) * r1, 0, Mathf.Sin(a1) * r1);
                    var d = centre + new Vector3(Mathf.Cos(a1) * hole, 0, Mathf.Sin(a1) * hole);
                    Quad(a, b, c, d, colour);
                    Quad(a + Vector3.down * .055f, d + Vector3.down * .055f, c + Vector3.down * .055f, b + Vector3.down * .055f, colour * .62f);
                    Quad(b, b + Vector3.down * .055f, c + Vector3.down * .055f, c, colour * .82f);
                    Quad(d, c, c + Vector3.down * .055f, d + Vector3.down * .055f, colour * .72f);
                }
            }

            public Mesh Finish(string name, float targetWidth)
            {
                var bounds = new Bounds(vertices[0], Vector3.zero);
                foreach (var point in vertices) bounds.Encapsulate(point);
                float scale = targetWidth / Mathf.Max(.01f, bounds.size.x, bounds.size.z);
                var centre = bounds.center;
                for (int i = 0; i < vertices.Count; i++)
                {
                    var point = (vertices[i] - new Vector3(centre.x, bounds.min.y, centre.z)) * scale;
                    point.y += .012f;
                    vertices[i] = point;
                }
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetColors(colours);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        static void AuthorAudio()
        {
            string[] names = { "Biomass", "Chitin", "Scrap", "Electronics" };
            var bank = AssetDatabase.LoadAssetAtPath<WorldSoundBank>("Assets/_Game/World/Resources/WorldSoundBank.asset");
            if (!bank) throw new InvalidOperationException("WorldSoundBank is missing.");
            var cues = bank.cues.Where(c => c.id < WorldSound.SalvageBiomass || c.id > WorldSound.SalvageElectronics).ToList();
            for (int i = 0; i < 4; i++)
            {
                string path = Root + "/Audio/Collect " + names[i] + ".wav";
                File.WriteAllBytes(path, Wave(names[i], 8101 + i * 97));
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                cues.Add(new WorldSoundBank.Cue
                {
                    id = (WorldSound)((int)WorldSound.SalvageBiomass + i),
                    clip = clip,
                    gain = i == 2 ? .34f : .28f,
                    spatialBlend = 1,
                    pitch = new Vector2(.96f, 1.04f),
                    near = 1.2f,
                    far = 12,
                    priority = 126,
                    instances = 2,
                    loop = false,
                    occlusion = true
                });
            }
            bank.cues = cues.ToArray();
            EditorUtility.SetDirty(bank);
        }

        static byte[] Wave(string kind, int seed)
        {
            const int rate = 22050, channels = 1, bits = 16;
            int count = (int)(rate * .24f);
            var random = new System.Random(seed);
            var samples = new short[count];
            float filtered = 0, previousNoise = 0;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)rate, envelope = Mathf.Exp(-t * (kind == "Scrap" ? 17 : 24));
                float noise = (float)random.NextDouble() * 2 - 1;
                filtered = Mathf.Lerp(filtered, noise, kind == "Biomass" ? .055f : .24f);
                float sample = kind switch
                {
                    "Scrap" => (Mathf.Sin(t * 2 * Mathf.PI * 347) * .42f + Mathf.Sin(t * 2 * Mathf.PI * 593) * .24f +
                        Mathf.Sin(t * 2 * Mathf.PI * 887) * .13f + (noise - previousNoise) * .12f) * envelope,
                    "Electronics" => (Mathf.Sin(t * 2 * Mathf.PI * 1180) * Mathf.Exp(-t * 75) * .42f +
                        Mathf.Sin(t * 2 * Mathf.PI * 390) * .20f + filtered * .15f) * envelope,
                    "Chitin" => (filtered * .75f + (noise - previousNoise) * .18f + Mathf.Sin(t * 2 * Mathf.PI * 180) * .12f) *
                        (Mathf.Exp(-t * 29) + .45f * Mathf.Exp(-Mathf.Abs(t - .065f) * 90)),
                    _ => (filtered * .52f + Mathf.Sin(t * 2 * Mathf.PI * 104) * .24f + Mathf.Sin(t * 2 * Mathf.PI * 163) * .12f) * envelope
                };
                float fade = Mathf.Clamp01((count - i) / 180f) * Mathf.Clamp01(i / 16f);
                samples[i] = (short)(Mathf.Clamp(sample * fade, -.95f, .95f) * short.MaxValue);
                previousNoise = noise;
            }
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + samples.Length * 2);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16); writer.Write((short)1); writer.Write((short)channels);
            writer.Write(rate); writer.Write(rate * channels * bits / 8); writer.Write((short)(channels * bits / 8)); writer.Write((short)bits);
            writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(samples.Length * 2);
            foreach (var sample in samples) writer.Write(sample);
            return stream.ToArray();
        }
    }
}
#endif
