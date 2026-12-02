using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace Raid.UI.Editor
{
    public static partial class UiPrefabAuthoring
    {
        const string KrakenArt = "Assets/_Game/UI/Overhaul/Menu/Art/";
        static readonly Vector2 PaintingSize = new(1672, 941);

        [MenuItem("RAID/UI/Install MM-01 on MenuView")]
        public static void InstallKrakenMenu()
        {
            string path = PrefabFolder + "/MenuView.prefab";
            using var edit = new PrefabUtility.EditPrefabContentsScope(path);
            var view = edit.prefabContentsRoot.GetComponent<MenuView>();
            if (view.presentation) return;
            LoadAuthoringFont();
            AuthorKrakenMenu(view);
            AssetDatabase.SaveAssets();
        }

        static Material MenuMaterial(string name, Shader shader)
        {
            string path = KrakenArt + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat) return mat;
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static TMP_FontAsset TitleFont()
        {
            const string dir = "Assets/_Game/UI/Overhaul/Fonts/";
            const string path = dir + "Lato-Light-Title.asset";
            var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (asset) return asset;
            var ttf = AssetDatabase.LoadAssetAtPath<Font>(dir + "Lato-Light.ttf");
            asset = TMP_FontAsset.CreateFontAsset(ttf, 100, 10, GlyphRenderMode.SDFAA, 512, 512, AtlasPopulationMode.Dynamic, false);
            if (!asset.TryAddCharacters("FISH ORBE D", out string missing))
                throw new System.InvalidOperationException("Missing title glyphs: " + missing);
            asset.atlasPopulationMode = AtlasPopulationMode.Static;
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.AddObjectToAsset(asset.material, asset);
            foreach (var atlas in asset.atlasTextures) AssetDatabase.AddObjectToAsset(atlas, asset);
            EditorUtility.SetDirty(asset);
            return asset;
        }

        static void SetPoint(RectTransform rect, float x, float y, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(x,y);
            rect.pivot = new Vector2(0,.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
        }

        static void AuthorKrakenMenu(MenuView view)
        {
            var skin = view.presentation = view.gameObject.AddComponent<MainMenuPresentation>();
            skin.panel = view.title.transform.parent.gameObject.AddComponent<CanvasGroup>();
            var main = (RectTransform)view.solo.transform.parent;
            main.SetParent(view.transform, false);
            main.anchorMin = Vector2.zero; main.anchorMax = Vector2.one;
            main.offsetMin = main.offsetMax = Vector2.zero;
            skin.main = main.gameObject.AddComponent<CanvasGroup>();
            var art = Full(view, "Kraken · animated painting");
            art.SetAsFirstSibling();
            art.gameObject.AddComponent<Canvas>().additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1;
            var comp = skin.composition = art.gameObject.AddComponent<KrakenComposition>();
            var picture = comp.painting = Node(art, "Registered art planes", Vector2.zero, PaintingSize);
            var plateMat = MenuMaterial("KrakenPlate", AssetDatabase.LoadAssetAtPath<Shader>(KrakenArt + "KrakenPlate.shader"));
            var mistMat = MenuMaterial("WaterVeil", AssetDatabase.LoadAssetAtPath<Shader>(KrakenArt + "WaterVeil.shader"));
            mistMat.SetTexture("_SeaMist", AssetDatabase.LoadAssetAtPath<Texture3D>(KrakenArt + "SeaMist.asset"));
            mistMat.SetTexture("_Shelter", AssetDatabase.LoadAssetAtPath<Texture2D>(KrakenArt + "MistShelter.asset"));
            EditorUtility.SetDirty(mistMat);
            var plates = new List<KrakenComposition.Plate>();
            var mist = new List<KrakenComposition.Veil>();

            KrakenComposition.Plate Plate(string name, int x, int top, float depth, Vector2 amplitude = default,
                float period = 12, float phase = 0, params Vector2[] path)
            {
                string file = KrakenArt + name + ".png";
                var importer = (TextureImporter)AssetImporter.GetAtPath(file);
                if (importer.npotScale != TextureImporterNPOTScale.None || importer.mipmapEnabled ||
                    importer.wrapMode != TextureWrapMode.Clamp || importer.textureCompression != TextureImporterCompression.Uncompressed)
                {
                    importer.npotScale = TextureImporterNPOTScale.None; importer.mipmapEnabled = false;
                    importer.wrapMode = TextureWrapMode.Clamp; importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.SaveAndReimport();
                }
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(file);
                Vector2 size = new(tex.width,tex.height);
                var rect = Node(picture, name, new Vector2(x + size.x/2 - PaintingSize.x/2, PaintingSize.y/2-top-size.y/2), size);
                RawImage graphic;
                if (path.Length > 0) {
                    var arm = rect.gameObject.AddComponent<KrakenArmGraphic>();
                    for (int i=0; i<path.Length; i++) path[i] -= new Vector2(x,top);
                    arm.spine = path;
                    graphic = arm;
                } else graphic = rect.gameObject.AddComponent<RawImage>();
                graphic.texture = tex; graphic.raycastTarget = false; graphic.material = plateMat;
                var layer = new KrakenComposition.Plate { graphic=graphic, depth=depth, wavePixels=amplitude, period=period, phase=phase };
                plates.Add(layer);
                return layer;
            }
            RawImage Air(string name)
            {
                var image = Full(picture,name).gameObject.AddComponent<RawImage>();
                image.raycastTarget = false; image.material = mistMat;
                return image;
            }
            void Veil(string name, float height, float opacity, float dx, float dy)
            {
                mist.Add(new KrakenComposition.Veil { graphic=Air(name), height=height, opacity=opacity, drift=new Vector2(dx,dy) });
            }
            void Curl(KrakenComposition.Plate plate, float from, float degrees, float seconds, float phase)
            {
                var arm = (KrakenArmGraphic)plate.graphic;
                arm.curlFrom = from; arm.curlDegrees = degrees; arm.curlPeriod = seconds; arm.curlPhase = phase;
            }
            Plate("Water",0,0,.05f).paintMotion = KrakenComposition.PaintMotion.Water;
            comp.rays = Air("Surface rays");
            var distant = Plate("DistantCoil",765,345,.15f,new Vector2(2,2.4f),15,.6f,
                new(1140,542),new(900,535),new(853,483),new(923,423),new(1008,431),new(1051,475));
            Veil("Distant silt",.47f,.32f,.011f,.0012f);
            Curl(distant,.69f,13.5f,13.4f,3.8f);
            var upper = Plate("HighArm",525,116,.38f,new Vector2(5.2f,4.2f),11.8f,2,
                new(1159,495),new(891,571),new(708,527),new(658,444),new(702,337),new(828,241),new(949,201),new(1011,225),new(1035,282),new(1007,326),new(972,321),new(981,292));
            Veil("Current behind the mantle",.30f,.39f,-.017f,.0018f);
            Curl(upper,.74f,22f,10.1f,.4f);
            Plate("Mantle",790,22,.55f).paintMotion = KrakenComposition.PaintMotion.Mantle;
            Plate("EyeL",1108,377,.55f).paintMotion = KrakenComposition.PaintMotion.Mantle;
            Plate("EyeR",1277,355,.55f).paintMotion = KrakenComposition.PaintMotion.Mantle;
            var left = Plate("LidL",1108,377,.55f);
            left.eyelid = true; left.seamHeights = new Vector2(.53f,.24f);
            left.paintMotion = KrakenComposition.PaintMotion.Mantle;
            var right = Plate("LidR",1277,355,.55f);
            right.eyelid = true; right.seamHeights = new Vector2(.22f,.84f);
            right.paintMotion = KrakenComposition.PaintMotion.Mantle;
            var rightArm = Plate("RightCurl",1390,320,.63f,new Vector2(2.4f,3.8f),10.6f,1.2f,
                new(1660,419),new(1540,400),new(1463,450),new(1446,508),new(1471,550),new(1501,538));
            Curl(rightArm,.57f,26f,7.7f,2.45f);
            var near = Plate("NearCoil",302,533,.78f,new Vector2(6.7f,5.6f),13.1f,4.5f,
                new(406,795),new(454,698),new(531,632),new(643,620),new(745,638),new(819,691),new(847,754),new(822,807),new(776,814),new(748,786),new(778,770));
            Curl(near,.71f,27f,12.6f,4.9f);
            var sweep = Plate("NearSweep",849,525,.87f,new Vector2(2.2f,3.2f),15.5f,3,
                new(1660,636),new(1470,670),new(1287,780),new(1110,884),new(971,934));
            Veil("Foreground haze",.15f,.45f,.023f,-.0024f);
            // This arm crosses the bottom edge. Its free end is outside the painting.
            Curl(sweep,.74f,0,16.4f,1.7f);
            comp.plates = plates.ToArray(); comp.mist = mist.ToArray();

            var face = TitleFont();
            void Title(string line, float size, float y, float spacing)
            {
                var label = Text(main,line,line,size,new Color(.94f,.97f,.97f),Vector2.zero,new Vector2(660,114));
                label.font = face; label.characterSpacing = spacing;
                SetPoint(label.rectTransform,.069f,y,new Vector2(690,110));
            }
            Title("FISH OR",67,.807f,9f);
            Title("BE FISHED",88,.726f,3.5f);

            var buttons = new[] { view.solo,view.createSession,view.joinSession,view.mainSettings,view.mainQuit };
            var haloMat = MenuMaterial("Selection halo",font.material.shader);
            haloMat.CopyPropertiesFromMaterial(font.material);
            haloMat.SetFloat("_FaceDilate", .3f);
            haloMat.SetFloat("_OutlineSoftness", .95f);
            EditorUtility.SetDirty(haloMat);
            skin.choices = new MainMenuChoice[buttons.Length];
            for (int i=0; i<buttons.Length; i++)
            {
                var button = buttons[i];
                var feedback = button.GetComponent<UiButtonFeedback>();
                if (feedback) Object.DestroyImmediate(feedback);
                foreach(var border in button.GetComponents<UnityEngine.UI.Outline>()) Object.DestroyImmediate(border);
                button.image.sprite = null; button.image.color = Color.clear;
                button.transition = Selectable.Transition.None;
                float y = .540f-i*.0734f;
                SetPoint((RectTransform)button.transform,.072f,y,new Vector2(420,65));
                var label = button.GetComponentInChildren<TMP_Text>(true);
                if (button == view.mainQuit) label.text = "Выход";
                label.fontSize=38; label.alignment=TextAlignmentOptions.MidlineLeft;
                SetPoint(label.rectTransform,0,.5f,new Vector2(420,60));
                var halo = Object.Instantiate(label,button.transform);
                halo.name="Selection glow"; halo.transform.SetAsFirstSibling();
                halo.fontSharedMaterial=haloMat; halo.alpha=0;
                var item = button.gameObject.AddComponent<MainMenuChoice>();
                item.button=button; item.caption=label; item.halo=halo; item.presentation=skin;
                skin.choices[i]=item;
                var nav=button.navigation; nav.mode=Navigation.Mode.Explicit;
                nav.selectOnUp=buttons[(i+buttons.Length-1)%buttons.Length];
                nav.selectOnDown=buttons[(i+1)%buttons.Length]; button.navigation=nav;
            }
            var marker=Image(main,"Selection",Sprite("RoundedSurface"),Color.white,Vector2.zero,new Vector2(4,38));
            marker.type=UnityEngine.UI.Image.Type.Sliced;
            skin.marker=marker.rectTransform; SetPoint(skin.marker,.060f,.540f,new Vector2(4,38));
            SetPoint(view.mainStatus.rectTransform,.072f,.135f,new Vector2(640,82));
            view.mainStatus.alignment = TextAlignmentOptions.MidlineLeft;
            skin.panel.alpha = 0; skin.panel.gameObject.SetActive(false);
            main.gameObject.SetActive(true);
            AuthorCreateSession(view);
            AuthorJoinSession(view);
            AuthorSettings(view);
            AuthorExitDialog(view);
        }
    }
}
