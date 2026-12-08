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
            AuthorCollectionVfx();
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
                var builder = new MeshBuilder(9109 + index * 137);
                Build(index, builder);
                var generated = builder.Finish(id, .74f + (index % 4) * .035f);
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if (mesh)
                {
                    EditorUtility.CopySerialized(generated, mesh);
                    Object.DestroyImmediate(generated);
                }
                else
                {
                    mesh = generated;
                    AssetDatabase.CreateAsset(mesh, meshPath);
                }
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
            g.Shell(new Vector3(-.08f, .025f, .02f), .32f, .22f, 14, Shell, Pearl);
            for (int rib = 0; rib < 6; rib++)
                g.Tube(new[] { new Vector3(-.28f + rib * .065f, .03f, -.16f), new Vector3(-.25f + rib * .065f, .12f, .15f) },
                    new[] { .012f, .008f }, rib % 2 == 0 ? Pearl : ShellDark, 5);
            g.Claw(new Vector3(-.29f, .045f, -.24f), -.45f, Shell, ShellDark);
            for (int i = 0; i < 4; i++)
                g.Tube(new[] { new Vector3(.12f + i * .055f, .025f, -.24f + i * .07f), new Vector3(.20f + i * .045f, .04f, -.18f + i * .07f) },
                    new[] { .034f - i * .004f, .028f - i * .004f }, i % 2 == 0 ? Shell : ShellDark, 7, true);
            for (int i = 0; i < 7; i++)
                g.CurvedPlate(new Vector3(g.Range(-.24f, .25f), .02f, g.Range(-.26f, .26f)),
                    new Vector2(g.Range(.07f, .14f), g.Range(.06f, .11f)), .012f, g.Range(-.025f, .035f),
                    Quaternion.Euler(g.Range(-12, 12), g.Range(0, 360), g.Range(-9, 9)), Shell);
            for (int i = 0; i < 5; i++)
                g.Shard(new Vector3(g.Range(-.34f, .31f), .014f, g.Range(-.33f, .29f)), g.Range(.025f, .055f), ShellDark);
        }

        static void ShellCluster(MeshBuilder g)
        {
            g.Shell(new Vector3(-.19f, .012f, -.04f), .26f, -.35f, 11, Shell, Pearl);
            g.Shell(new Vector3(.17f, .025f, .11f), .22f, 1.6f, 10, ShellDark, Shell);
            g.Shell(new Vector3(.09f, .012f, -.24f), .15f, 2.8f, 8, Shell, Pearl);
            for (int i = 0; i < 9; i++)
            {
                float angle = i * .72f;
                g.Tube(new[] { new Vector3(-.28f, .025f, -.12f + i * .022f), new Vector3(-.08f, .08f, -.10f + i * .024f) },
                    new[] { .008f, .005f }, i % 3 == 0 ? Pearl : ShellDark, 5);
            }
            for (int i = 0; i < 16; i++)
                g.CurvedPlate(new Vector3(g.Range(-.34f, .34f), .012f, g.Range(-.30f, .30f)),
                    new Vector2(g.Range(.035f, .08f), g.Range(.025f, .07f)), .009f, g.Range(-.01f, .025f),
                    Quaternion.Euler(g.Range(-8, 8), g.Range(0, 360), g.Range(-8, 8)), i % 3 == 0 ? Pearl : Shell);
        }

        static void ShedCarapace(MeshBuilder g)
        {
            g.Shell(new Vector3(0, .035f, .02f), .33f, .1f, 14, ShellDark, Shell);
            for (int i = 0; i < 6; i++)
            {
                var at = new Vector3(-.27f + i * .105f, .022f, -.25f - i * .012f);
                g.Tube(new[] { at, at + new Vector3(.065f, .025f, -.07f) }, new[] { .052f - i * .004f, .041f - i * .004f },
                    i % 2 == 0 ? Shell : ShellDark, 8, true);
            }
            for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 4; i++)
                g.Tube(new[] { new Vector3(side * .13f, .035f, -.12f + i * .09f), new Vector3(side * .29f, .025f, -.17f + i * .09f),
                    new Vector3(side * .35f, .014f, -.20f + i * .08f) }, new[] { .022f, .014f, .007f }, ShellDark, 6, true);
            for (int i = 0; i < 5; i++)
                g.CurvedPlate(new Vector3(-.20f + i * .09f, .015f, .17f + (i % 2) * .045f), new Vector2(.07f, .10f), .009f,
                    .035f, Quaternion.Euler(0, i * 31, 0), Shell);
        }

        static void ChitinPlates(MeshBuilder g)
        {
            for (int i = 0; i < 11; i++)
                g.CurvedPlate(new Vector3(g.Range(-.25f, .25f), .015f + i * .006f, g.Range(-.23f, .23f)),
                    new Vector2(g.Range(.10f, .21f), g.Range(.07f, .15f)), g.Range(.009f, .020f), g.Range(.025f, .075f),
                    Quaternion.Euler(g.Range(-14, 14), g.Range(0, 360), g.Range(-12, 12)), i % 3 == 0 ? Pearl : Shell);
            for (int i = 0; i < 10; i++)
                g.Tube(new[] { new Vector3(g.Range(-.25f, .25f), .025f, g.Range(-.24f, .24f)), new Vector3(g.Range(-.25f, .25f), .045f, g.Range(-.24f, .24f)) },
                    new[] { .006f, .003f }, i % 2 == 0 ? ShellDark : Pearl, 5);
            for (int i = 0; i < 9; i++)
                g.Shard(new Vector3(g.Range(-.34f, .34f), .01f, g.Range(-.30f, .30f)), g.Range(.025f, .06f), ShellDark);
        }

        static void TangledKelp(MeshBuilder g)
        {
            for (int i = 0; i < 14; i++)
                g.Blade(new Vector3(g.Range(-.20f, .20f), .012f + (i % 3) * .009f, g.Range(-.18f, .18f)), g.Range(.25f, .48f),
                    g.Range(.07f, .13f), g.Range(0, 360), g.Range(.04f, .15f), i % 3 == 0 ? KelpLight : Kelp);
            for (int i = 0; i < 6; i++)
            {
                float yaw = i * 1.13f;
                g.Tube(new[]
                {
                    new Vector3(Mathf.Cos(yaw) * .25f, .025f, Mathf.Sin(yaw) * .21f),
                    new Vector3(-Mathf.Sin(yaw) * .18f, .055f, Mathf.Cos(yaw) * .19f),
                    new Vector3(-Mathf.Cos(yaw) * .23f, .025f, -Mathf.Sin(yaw) * .19f)
                }, new[] { .018f, .023f, .010f }, i % 2 == 0 ? KelpLight : Kelp, 6);
            }
            for (int i = 0; i < 3; i++)
                g.Blade(new Vector3(-.18f + i * .14f, .025f, -.14f + i * .08f), .31f, .09f, i * 87f, .07f, KelpLight);
        }

        static void OrganicDeposits(MeshBuilder g)
        {
            g.PorousGrowth(new Vector3(-.16f, .02f, -.03f), new Vector3(.20f, .15f, .17f), Organic);
            g.PorousGrowth(new Vector3(.13f, .025f, .10f), new Vector3(.17f, .20f, .14f), Kelp);
            for (int i = 0; i < 3; i++)
                g.CurvedPlate(new Vector3(g.Range(-.27f, .27f), .012f, g.Range(-.25f, .25f)), new Vector2(.11f, .08f), .012f,
                    .025f, Quaternion.Euler(0, g.Range(0, 360), 0), Organic);
        }

        static void DeadGrowth(MeshBuilder g)
        {
            for (int i = 0; i < 11; i++)
            {
                var root = new Vector3(g.Range(-.24f, .24f), .012f, g.Range(-.21f, .21f));
                var middle = root + new Vector3(g.Range(-.14f, .14f), g.Range(.05f, .16f), g.Range(-.12f, .12f));
                var tip = middle + new Vector3(g.Range(-.16f, .16f), g.Range(-.01f, .09f), g.Range(-.16f, .16f));
                g.Tube(new[] { root, middle, tip }, new[] { .024f, .017f, .007f }, i % 2 == 0 ? Kelp : KelpLight, 6);
            }
            for (int i = 0; i < 8; i++)
                g.Blade(new Vector3(g.Range(-.25f, .25f), .012f, g.Range(-.22f, .22f)), g.Range(.20f, .34f), g.Range(.055f, .095f),
                    g.Range(0, 360), .055f, i % 3 == 0 ? KelpLight : Kelp);
            for (int i = 0; i < 4; i++)
                g.Ellipsoid(new Vector3(g.Range(-.23f, .23f), .03f, g.Range(-.21f, .21f)), new Vector3(.07f, .035f, .06f),
                    Quaternion.identity, Organic, 6, 3);
        }

        static void OrganicRemains(MeshBuilder g)
        {
            for (int i = 0; i < 4; i++)
                g.Ellipsoid(new Vector3(-.20f + i * .12f, .045f + (i % 2) * .02f, g.Range(-.12f, .12f)),
                    new Vector3(.13f, .065f + i * .009f, .10f), Quaternion.Euler(0, i * 47, i * 7), Organic, 7, 4);
            for (int i = 0; i < 10; i++)
            {
                var root = new Vector3(g.Range(-.24f, .24f), .02f, g.Range(-.19f, .19f));
                g.Tube(new[] { root, root + new Vector3(g.Range(-.12f, .12f), .055f, g.Range(-.12f, .12f)),
                    root + new Vector3(g.Range(-.19f, .19f), .022f, g.Range(-.19f, .19f)) },
                    new[] { .015f, .011f, .003f }, i % 2 == 0 ? KelpLight : Kelp, 5);
            }
            for (int i = 0; i < 6; i++)
                g.CurvedPlate(new Vector3(-.20f + i * .075f, .015f, .15f + (i % 2) * .035f), new Vector2(.065f, .09f), .009f,
                    .035f, Quaternion.Euler(0, i * 41, 0), Organic);
        }

        static void CircuitBoard(MeshBuilder g)
        {
            g.CurvedPlate(Vector3.zero, new Vector2(.58f, .40f), .025f, .015f, Quaternion.Euler(0, 12, 0), Board);
            for (int i = 0; i < 12; i++)
            {
                float x = -.21f + (i % 4) * .13f, z = -.13f + (i / 4) * .12f;
                g.Box(new Vector3(x, .045f, z), new Vector3(.065f, .035f + (i % 3) * .012f, .048f), Quaternion.identity,
                    i % 4 == 0 ? Metal : Graphite);
                for (int pin = -1; pin <= 1; pin += 2)
                    g.Box(new Vector3(x + pin * .041f, .035f, z), new Vector3(.012f, .012f, .055f), Quaternion.identity, MetalLight);
            }
            for (int i = 0; i < 16; i++)
                g.Box(new Vector3(-.24f + (i % 6) * .082f, .029f, -.16f + (i / 6) * .10f), new Vector3(.055f, .006f, .008f),
                    Quaternion.Euler(0, (i % 3) * 45, 0), i % 4 == 0 ? Pearl : MetalLight);
            for (int i = 0; i < 6; i++)
            {
                var at = new Vector3(-.25f + i * .085f, .03f, -.17f);
                g.Tube(new[] { at, at + new Vector3(.025f, .065f, -.09f), at + new Vector3(.06f, .025f, -.17f) },
                    new[] { .007f, .006f, .003f }, i % 2 == 0 ? MetalLight : Graphite, 5);
            }
            for (int i = 0; i < 6; i++)
                g.Box(new Vector3(-.22f + i * .085f, .035f, .15f), new Vector3(.025f, .035f, .05f), Quaternion.identity, MetalLight);
            g.Shard(new Vector3(.30f, .015f, .15f), .09f, Board);
        }

        static void DamagedSensor(MeshBuilder g)
        {
            g.Box(new Vector3(-.08f, .10f, 0), new Vector3(.34f, .18f, .28f), Quaternion.Euler(0, -14, 0), Graphite);
            g.Tube(new[] { new Vector3(.08f, .12f, 0), new Vector3(.23f, .13f, 0) }, new[] { .14f, .12f }, Metal, 10, true);
            g.Tube(new[] { new Vector3(.225f, .13f, 0), new Vector3(.235f, .13f, 0) }, new[] { .09f, .062f }, Indicator, 10, true);
            for (int i = 0; i < 4; i++)
                g.Box(new Vector3(-.18f + (i % 2) * .17f, .025f, -.12f + (i / 2) * .24f), new Vector3(.055f, .05f, .045f),
                    Quaternion.Euler(0, -14, 0), Metal);
            g.Tube(new[] { new Vector3(-.24f, .08f, -.05f), new Vector3(-.36f, .04f, -.14f), new Vector3(-.29f, .02f, -.29f),
                new Vector3(-.34f, .015f, -.35f) }, new[] { .025f, .018f, .011f, .004f }, Graphite, 7);
            for (int i = 0; i < 7; i++)
                g.CurvedPlate(new Vector3(g.Range(-.29f, .27f), .012f, g.Range(-.25f, .25f)), new Vector2(.08f, .06f), .014f,
                    g.Range(-.015f, .025f), Quaternion.Euler(g.Range(-8, 8), g.Range(0, 360), 0), Metal);
            g.Shard(new Vector3(.24f, .06f, .10f), .07f, Indicator);
            g.Shard(new Vector3(.22f, .04f, -.08f), .045f, Indicator);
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
                for (int j = 0; j < 5; j++)
                    g.Box(new Vector3(-.12f + i * .12f, .10f + i * .025f, -.11f + j * .052f),
                        new Vector3(.055f, .035f, .025f), Quaternion.identity, j % 3 == 0 ? Metal : Graphite);
            }
            for (int i = 0; i < 8; i++)
                g.Box(new Vector3(-.21f + i * .055f, .16f, -.16f), new Vector3(.018f, .12f, .07f), Quaternion.identity, MetalLight);
            for (int i = 0; i < 7; i++)
                g.Tube(new[] { new Vector3(-.20f + i * .06f, .10f, -.12f), new Vector3(-.16f + i * .05f, .18f, .02f),
                    new Vector3(-.20f + i * .06f, .06f, .19f) }, new[] { .007f, .006f, .003f }, i == 0 ? Indicator : MetalLight, 5);
            g.CurvedPlate(new Vector3(.29f, .035f, -.19f), new Vector2(.18f, .14f), .025f, .07f, Quaternion.Euler(11, 23, 18), Metal);
        }

        static void ControlPanel(MeshBuilder g)
        {
            g.CurvedPlate(new Vector3(0, .035f, 0), new Vector2(.54f, .38f), .055f, .025f, Quaternion.Euler(4, -9, 3), Metal);
            for (int i = 0; i < 10; i++)
            {
                var at = new Vector3(-.20f + (i % 5) * .085f, .08f, -.10f + (i / 5) * .10f);
                g.Tube(new[] { at, at + Vector3.up * .025f }, new[] { .023f, .020f }, i == 6 ? Indicator : Graphite, 7);
            }
            g.Box(new Vector3(.15f, .075f, .09f), new Vector3(.14f, .025f, .08f), Quaternion.identity, Graphite);
            for (int i = 0; i < 5; i++)
                g.Box(new Vector3(.10f + i * .023f, .091f, .09f), new Vector3(.012f, .006f, .055f), Quaternion.identity, Indicator);
            for (int i = 0; i < 8; i++)
                g.CurvedPlate(new Vector3(g.Range(-.30f, .30f), .012f, g.Range(-.25f, .25f)), new Vector2(.07f, .055f), .016f,
                    g.Range(-.015f, .025f), Quaternion.Euler(0, g.Range(0, 360), 0), i % 2 == 0 ? Metal : Graphite);
            g.Tube(new[] { new Vector3(-.22f, .04f, -.12f), new Vector3(-.35f, .03f, -.21f), new Vector3(-.28f, .015f, -.30f) },
                new[] { .012f, .009f, .004f }, Graphite, 5);
        }

        static void TwistedPlates(MeshBuilder g)
        {
            for (int i = 0; i < 7; i++)
                g.CurvedPlate(new Vector3(g.Range(-.18f, .18f), .02f + i * .018f, g.Range(-.17f, .17f)),
                    new Vector2(g.Range(.22f, .36f), g.Range(.13f, .23f)), .018f, g.Range(.04f, .11f),
                    Quaternion.Euler(g.Range(-18, 18), g.Range(0, 360), g.Range(-18, 18)), i % 3 == 0 ? Corrosion : Metal);
            for (int i = 0; i < 14; i++)
                g.Shard(new Vector3(g.Range(-.33f, .33f), .012f, g.Range(-.29f, .29f)), g.Range(.025f, .065f), MetalLight);
            g.Tube(new[] { new Vector3(-.28f, .05f, -.22f), new Vector3(-.08f, .07f, -.28f) }, new[] { .055f, .045f }, Metal, 8, true);
            for (int i = 0; i < 5; i++)
                g.Box(new Vector3(-.20f + i * .09f, .035f, .18f), new Vector3(.045f, .012f, .025f), Quaternion.Euler(0, i * 37, 0), Corrosion);
        }

        static void BrokenPipes(MeshBuilder g)
        {
            g.Tube(new[] { new Vector3(-.30f, .075f, -.14f), new Vector3(.04f, .09f, -.08f) }, new[] { .075f, .065f }, Metal, 10, true);
            g.Tube(new[] { new Vector3(-.10f, .06f, .18f), new Vector3(.22f, .11f, .24f) }, new[] { .055f, .07f }, Corrosion, 9, true);
            g.Tube(new[] { new Vector3(.17f, .05f, -.26f), new Vector3(.31f, .06f, -.06f) }, new[] { .045f, .04f }, MetalLight, 8, true);
            g.Tube(new[] { new Vector3(-.04f, .09f, -.08f), new Vector3(.02f, .09f, -.07f) }, new[] { .10f, .10f }, Graphite, 9, true);
            g.Tube(new[] { new Vector3(-.27f, .075f, -.14f), new Vector3(-.23f, .08f, -.13f) }, new[] { .105f, .105f }, MetalLight, 10, true);
            for (int i = 0; i < 7; i++)
                g.CurvedPlate(new Vector3(g.Range(-.28f, .28f), .015f, g.Range(-.28f, .28f)), new Vector2(.09f, .06f), .02f,
                    g.Range(-.015f, .025f), Quaternion.Euler(0, g.Range(0, 360), 0), Metal);
            for (int i = 0; i < 6; i++)
                g.Tube(new[] { new Vector3(-.25f + i * .095f, .025f, .30f), new Vector3(-.22f + i * .095f, .025f, .30f) },
                    new[] { .025f, .025f }, MetalLight, 6);
        }

        static void MechanicalComponents(MeshBuilder g)
        {
            g.Gear(new Vector3(-.12f, .065f, 0), .23f, .10f, 12, Metal);
            g.Box(new Vector3(.19f, .08f, -.05f), new Vector3(.24f, .14f, .30f), Quaternion.Euler(0, 18, 0), Graphite);
            g.CurvedPlate(new Vector3(.20f, .16f, -.04f), new Vector2(.19f, .23f), .025f, .055f, Quaternion.Euler(12, 18, 9), Corrosion);
            g.Tube(new[] { new Vector3(-.12f, .05f, 0), new Vector3(.03f, .09f, .02f), new Vector3(.16f, .10f, .06f) },
                new[] { .055f, .045f, .025f }, MetalLight, 8);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI * 2 / 8;
                g.Tube(new[] { new Vector3(Mathf.Cos(angle) * .29f, .03f, Mathf.Sin(angle) * .25f),
                    new Vector3(Mathf.Cos(angle) * .29f + .035f, .03f, Mathf.Sin(angle) * .25f) }, new[] { .028f, .028f }, MetalLight, 6);
            }
            for (int i = 0; i < 7; i++)
                g.CurvedPlate(new Vector3(g.Range(-.30f, .30f), .015f, g.Range(-.26f, .26f)), new Vector2(.075f, .06f), .018f,
                    g.Range(-.015f, .025f), Quaternion.Euler(0, g.Range(0, 360), 0), Metal);
        }

        static void StructuralDebris(MeshBuilder g)
        {
            for (int i = 0; i < 6; i++)
            {
                var a = new Vector3(-.30f + i * .10f, .03f, -.25f + i * .075f);
                var b = a + new Vector3(.23f, .07f + i * .012f, .15f);
                g.Tube(new[] { a, (a + b) * .5f + new Vector3(.025f, .02f, -.015f), b }, new[] { .035f, .030f, .022f },
                    i % 2 == 0 ? Metal : Corrosion, 5);
            }
            for (int i = 0; i < 7; i++)
                g.CurvedPlate(new Vector3(g.Range(-.25f, .25f), .025f + i * .008f, g.Range(-.22f, .22f)),
                    new Vector2(.20f, .065f), .025f, g.Range(.02f, .06f), Quaternion.Euler(g.Range(-9, 9), g.Range(0, 360), g.Range(-8, 8)), Metal);
            for (int i = 0; i < 12; i++)
                g.Shard(new Vector3(g.Range(-.34f, .34f), .012f, g.Range(-.30f, .30f)), g.Range(.025f, .065f), MetalLight);
            for (int i = 0; i < 4; i++)
                g.Box(new Vector3(-.20f + i * .12f, .035f, .18f), new Vector3(.06f, .035f, .08f), Quaternion.Euler(0, i * 29, 0), Graphite);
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

            public void CurvedPlate(Vector3 centre, Vector2 size, float thickness, float bend, Quaternion rotation, Color colour)
            {
                const int width = 4, depth = 3;
                var top = new Vector3[width, depth];
                var bottom = new Vector3[width, depth];
                for (int x = 0; x < width; x++)
                for (int z = 0; z < depth; z++)
                {
                    float u = x / (float)(width - 1) - .5f, v = z / (float)(depth - 1) - .5f;
                    float edge = x == 0 || x == width - 1 || z == 0 || z == depth - 1 ? Range(-.035f, .035f) : 0;
                    var local = new Vector3(u * size.x + edge, bend * (u * u * 1.8f + v * .35f) + Range(-.006f, .006f), v * size.y + edge * .6f);
                    top[x, z] = centre + rotation * (local + Vector3.up * thickness * .5f);
                    bottom[x, z] = centre + rotation * (local - Vector3.up * thickness * .5f);
                }
                for (int x = 0; x < width; x++)
                for (int z = 0; z < depth; z++)
                {
                    if (x > 0 && z > 0)
                    {
                        Quad(bottom[x - 1, z - 1], bottom[x, z - 1], bottom[x, z], bottom[x - 1, z], colour * .68f);
                        Quad(top[x - 1, z - 1], top[x - 1, z], top[x, z], top[x, z - 1], colour);
                    }
                    if (x > 0 && (z == 0 || z == depth - 1))
                        Quad(bottom[x - 1, z], top[x - 1, z], top[x, z], bottom[x, z], colour * .82f);
                    if (z > 0 && (x == 0 || x == width - 1))
                        Quad(bottom[x, z - 1], top[x, z - 1], top[x, z], bottom[x, z], colour * .78f);
                }
            }

            public void Claw(Vector3 root, float yaw, Color outer, Color inner)
            {
                var rotation = Quaternion.Euler(0, yaw * Mathf.Rad2Deg, 0);
                Vector3 Point(float x, float y, float z) => root + rotation * new Vector3(x, y, z);
                Tube(new[] { Point(0, 0, 0), Point(-.08f, .035f, -.10f), Point(-.02f, .06f, -.19f) },
                    new[] { .06f, .048f, .034f }, outer, 8, true);
                for (int side = -1; side <= 1; side += 2)
                {
                    Tube(new[] { Point(-.02f, .06f, -.19f), Point(side * .07f, .07f, -.27f), Point(side * .055f, .045f, -.36f) },
                        new[] { .037f, .024f, .007f }, outer, 7);
                    Tube(new[] { Point(side * .035f, .045f, -.20f), Point(side * .035f, .03f, -.29f) },
                        new[] { .018f, .008f }, inner, 6, true);
                }
                for (int i = 0; i < 3; i++)
                    CurvedPlate(Point(-.07f + i * .035f, .045f + i * .01f, -.08f - i * .04f), new Vector2(.07f, .06f), .012f,
                        .02f, rotation, outer);
            }

            public void PorousGrowth(Vector3 root, Vector3 radii, Color colour)
            {
                Ellipsoid(root + Vector3.up * radii.y * .55f, radii, Quaternion.Euler(4, 19, -7), colour, 8, 5);
                for (int i = 0; i < 4; i++)
                {
                    float angle = i * Mathf.PI * 2 / 4;
                    var at = root + new Vector3(Mathf.Cos(angle) * radii.x * .72f, radii.y * .8f, Mathf.Sin(angle) * radii.z * .72f);
                    Tube(new[] { at, at + Vector3.up * (radii.y * .55f) }, new[] { radii.x * .17f, radii.x * .12f }, colour * .55f, 5, true);
                }
                for (int i = 0; i < 3; i++)
                {
                    var at = root + new Vector3(Range(-radii.x, radii.x), radii.y * .45f, Range(-radii.z, radii.z));
                    Tube(new[] { at, at + new Vector3(Range(-.06f, .06f), radii.y * .65f, Range(-.05f, .05f)) },
                        new[] { radii.x * .12f, radii.x * .05f }, colour * 1.08f, 6);
                }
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

        static void AuthorCollectionVfx()
        {
            EnsureFolder(Root + "/VFX");
            const int side = 128;
            var texture = new Texture2D(side, side, TextureFormat.RGBA32, true);
            var random = new System.Random(7719);
            var pixels = new Color[side * side];
            float noise = random.Next(1000) * .001f;
            for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                float nx = (x + .5f) / side * 2 - 1, ny = (y + .5f) / side * 2 - 1;
                float radius = Mathf.Sqrt(nx * nx + ny * ny);
                float wisps = Mathf.PerlinNoise(x * .071f + noise, y * .083f - noise) * .24f;
                float alpha = Mathf.Clamp01((1 - radius + wisps) * 1.25f);
                alpha = alpha * alpha * (3 - 2 * alpha);
                pixels[y * side + x] = new Color(1, 1, 1, alpha);
            }
            texture.SetPixels(pixels);
            texture.Apply();
            string texturePath = Root + "/VFX/Sediment cloud.png";
            File.WriteAllBytes(texturePath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(texturePath, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();

            string materialPath = Root + "/VFX/Sediment.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                AssetDatabase.CreateAsset(material, materialPath);
            }
            material.shader = Shader.Find("Raid/Seabed Sediment");
            material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            material.renderQueue = 3000;

            var root = new GameObject("CollectVFX");
            ConfigureVfxSystem(root.AddComponent<ParticleSystem>(), material, false);
            var sediment = new GameObject("Sediment", typeof(ParticleSystem));
            sediment.transform.SetParent(root.transform, false);
            ConfigureVfxSystem(sediment.GetComponent<ParticleSystem>(), material, true);
            PrefabUtility.SaveAsPrefabAsset(root, ResourceRoot + "/CollectVFX.prefab");
            Object.DestroyImmediate(root);
            EditorUtility.SetDirty(material);
        }

        static void ConfigureVfxSystem(ParticleSystem system, Material material, bool sediment)
        {
            var main = system.main;
            main.duration = .8f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = sediment ? new ParticleSystem.MinMaxCurve(.25f, .5f) : new ParticleSystem.MinMaxCurve(.35f, .65f);
            main.startSpeed = sediment ? new ParticleSystem.MinMaxCurve(.55f, 1.15f) : new ParticleSystem.MinMaxCurve(.4f, .9f);
            main.startSize = sediment ? new ParticleSystem.MinMaxCurve(.012f, .028f) : new ParticleSystem.MinMaxCurve(.12f, .22f);
            main.startColor = Color.white;
            main.maxParticles = 32;
            var emission = system.emission;
            emission.enabled = true;
            emission.rateOverTime = 0;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0, (short)(sediment ? 14 : 8)) });
            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = sediment ? .14f : .07f;
            var velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-.06f, .06f);
            velocity.y = new ParticleSystem.MinMaxCurve(sediment ? -.05f : .08f, sediment ? .12f : .28f);
            velocity.z = new ParticleSystem.MinMaxCurve(-.06f, .06f);
            var drag = system.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.limit = sediment ? .25f : .45f;
            drag.dampen = .6f;
            var colours = system.colorOverLifetime;
            colours.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .08f), new GradientAlphaKey(0, 1) });
            colours.color = gradient;
            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = sediment ? new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .7f), new Keyframe(1, 0))) :
                new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .45f), new Keyframe(.25f, 1.15f), new Keyframe(1, 2.35f)));
            var rotation = system.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-1.4f, 1.4f);
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
            renderer.sortMode = ParticleSystemSortMode.OldestInFront;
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
