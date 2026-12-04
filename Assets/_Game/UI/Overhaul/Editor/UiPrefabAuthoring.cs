using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Audio;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Raid.UI.Editor
{
    public static partial class UiPrefabAuthoring
    {
        const string PrefabFolder = "Assets/_Game/UI/Overhaul/Prefabs";
        const string ResourceFolder = "Assets/_Game/UI/Overhaul/Resources/UiOverhaul";
        const string AudioFolder = "Assets/_Game/UI/Overhaul/Audio";
        static readonly Vector2 Board = new(1180, 810);
        static TMP_FontAsset font;

        [MenuItem("RAID/UI/Install editable UI")]
        public static void BuildAll()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play before authoring UI");
            var installedPrefab = ExistingPrefab("UiRoot");
            if (installedPrefab)
            {
                InstallInScene(installedPrefab);
                return;
            }
            Directory.CreateDirectory(PrefabFolder);
            Directory.CreateDirectory(AudioFolder);
            LoadAuthoringFont();
            ImportSprites();
            ImportInstrumentAtlas("DiveInstruments", 0, (int)DiveInstruments.Mark.Ball);
            ImportInstrumentAtlas("NereidEquipmentIcons", (int)DiveInstruments.Mark.Ball, (int)DiveInstruments.Mark.Crate + 1);
            var audio = BuildAudio();
            var hud = ExistingPrefab("HudView") ?? BuildHud();
            var menu = ExistingPrefab("MenuView") ?? BuildMenu();
            var terminal = ExistingPrefab("TerminalView") ?? BuildTerminal();
            var skills = ExistingPrefab("SkillTreeView") ?? BuildSkillTree();
            var cargo = ExistingPrefab("CargoView") ?? BuildCargo();
            var confirmation = ExistingPrefab("Confirmation") ?? BuildConfirmation();
            var receipt = ExistingPrefab("ProcessingReceiptHud") ?? BuildReceipt();
            BuildRoot(hud, menu, terminal, skills, cargo, confirmation, receipt, audio);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[RAID UI] Authored UI prefabs, sprites and mixer created.");
        }

        static GameObject ExistingPrefab(string name) =>
            AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/{name}.prefab");

        [MenuItem("RAID/UI/Show editable prefabs")]
        static void ShowPrefabs()
        {
            var folder = AssetDatabase.LoadAssetAtPath<DefaultAsset>(PrefabFolder);
            if (folder == null) { Debug.LogWarning("Install the editable UI in the gameplay scene first."); return; }
            Selection.activeObject = folder;
            EditorGUIUtility.PingObject(folder);
        }

        static void LoadAuthoringFont() =>
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Game/UI/Overhaul/Fonts/Jura/Jura-Regular.asset");

        static void ImportSprites()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            foreach (var path in Directory.GetFiles(ResourceFolder, "*.png", SearchOption.AllDirectories))
            {
                string asset = path.Replace('\\', '/');
                var importer = AssetImporter.GetAtPath(asset) as TextureImporter;
                if (importer == null || importer.textureType == TextureImporterType.Sprite) continue;
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                if (asset.Contains("/Generated/"))
                {
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.npotScale = TextureImporterNPOTScale.None;
                    importer.maxTextureSize = 1024;
                }
                importer.SaveAndReimport();
            }
        }

        static Sprite GeneratedSprite(string name) => Resources.Load<Sprite>("UiOverhaul/Generated/" + name);
        static Sprite Sprite(string name) => GeneratedSprite(name) ?? Resources.Load<Sprite>("UiOverhaul/" + name);
        const string InstrumentFolder = "Assets/_Game/UI/Overhaul/Hud/Resources/";

        static void ImportInstrumentAtlas(string atlas, int first, int end)
        {
            string path = InstrumentFolder + atlas + ".png";
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer.spriteImportMode == SpriteImportMode.Multiple &&
                AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().Count() == end - first) return;
            var sprites = new SpriteMetaData[end - first];
            for (int i = first; i < end; i++)
            {
                var mark = (DiveInstruments.Mark)i;
                bool equipment = first > 0;
                sprites[i-first] = new SpriteMetaData
                {
                    name = mark.ToString(),
                    rect = equipment ? new Rect((i-first)*96,0,96,96) : new Rect(i%8*96,(1-i/8)*96,96,96),
                    alignment = (int)SpriteAlignment.Center,
                    border = mark is DiveInstruments.Mark.Tile or DiveInstruments.Mark.SlotOutline ? Vector4.one*16 : Vector4.zero
                };
            }
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
#pragma warning disable CS0618
            importer.spritesheet = sprites;
#pragma warning restore CS0618
            importer.SaveAndReimport();
        }

        static Sprite Existing(DiveInstruments.Mark mark)
        {
            var generated = GeneratedSprite(mark.ToString());
            if (generated) return generated;
            string atlas = mark >= DiveInstruments.Mark.Ball ? "NereidEquipmentIcons" : "DiveInstruments";
            return AssetDatabase.LoadAllAssetsAtPath(InstrumentFolder + atlas + ".png")
                .OfType<Sprite>().Single(sprite => sprite.name == mark.ToString());
        }
        static Color Hex(string value) { ColorUtility.TryParseHtmlString("#" + value, out var color); return color; }
        static readonly Color TextColor = Hex("E5E9E5");
        static readonly Color Muted = Hex("A4B5AF");
        static readonly Color Cyan = Hex("A5E8DB");
        static readonly Color Edge = Hex("63736F");
        static readonly Color Steel = Hex("081416");
        static readonly Color PanelTint = Hex("152527");

        static RectTransform Node(Component parent, string name, Vector2 position, Vector2 size, Vector2? anchor = null, Vector2? pivot = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent == null ? null : parent.transform, false);
            rect.anchorMin = rect.anchorMax = anchor ?? new Vector2(.5f, .5f);
            rect.pivot = pivot ?? new Vector2(.5f, .5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        static RectTransform Full(Component parent, string name)
        {
            var rect = Node(parent, name, Vector2.zero, Vector2.zero);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        static Image Image(Component parent, string name, Sprite sprite, Color color, Vector2 position, Vector2 size, bool raycast = false)
        {
            var rect = Node(parent, name, position, size);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = raycast;
            image.preserveAspect = true;
            return image;
        }

        static Image Panel(Component parent, string name, Color color, Vector2 position, Vector2 size, bool raycast = false)
        {
            var image = Image(parent, name, Sprite("RoundedSurface"), color, position, size, raycast);
            image.type = UnityEngine.UI.Image.Type.Sliced;
            image.preserveAspect = false;
            return image;
        }

        static void StyleMonitor(Image surface)
        {
            surface.sprite = null;
            surface.type = UnityEngine.UI.Image.Type.Simple;
            ApplyMonitorMaterial(surface);
            surface.gameObject.AddComponent<RectMask2D>();

            var wash = Image(surface, "Screen glow", Sprite("SoftGlow"), new Color(.23f, .56f, .60f, .10f),
                new Vector2(140, 160), new Vector2(1370, 1120));
            wash.preserveAspect = false;
            wash.transform.SetAsFirstSibling();

            var bezel = Image(surface, "Screen border", Sprite("RoundedFrame"), new Color(.36f, .71f, .72f, .28f),
                Vector2.zero, Board - new Vector2(16, 16));
            bezel.type = UnityEngine.UI.Image.Type.Sliced;
            bezel.preserveAspect = false;
            bezel.pixelsPerUnitMultiplier = 3;
            bezel.transform.SetSiblingIndex(1);

            ScreenRule(surface, "Header rule", 268).transform.SetSiblingIndex(2);
        }

        static void ApplyMonitorMaterial(Image surface)
        {
            string path = ResourceFolder + "/MonitorSurface.mat";
            var material = AssetDatabase.LoadAssetAtPath<UnityEngine.Material>(path);
            if (!material)
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(ResourceFolder + "/MonitorSurface.shader");
                material = new UnityEngine.Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            surface.material = material;
            surface.color = Color.white;
        }

        static Image ScreenRule(Component page, string name, float y) =>
            Image(page, name, null, new Color(.37f, .68f, .68f, .45f), new Vector2(0, y), new Vector2(1088, 2));

        static void FitLabel(TMP_Text text, float width, float height, float min, float max)
        {
            text.rectTransform.sizeDelta = new Vector2(width, height);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.enableAutoSizing = true;
            text.fontSizeMin = min;
            text.fontSizeMax = max;
        }

        static TMP_Text Text(Component parent, string name, string value, float size, Color color, Vector2 position, Vector2 area, TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            var rect = Node(parent, name, position, area);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontWeight = FontWeight.Medium;
            text.text = value;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Ellipsis;
            return text;
        }

        static Button Button(Component parent, string name, string caption, Vector2 position, Vector2 size, bool primary = false)
        {
            var image = Panel(parent, name, primary ? Cyan : PanelTint, position, size, true);
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.12f, 1.16f, 1.14f, 1);
            colors.pressedColor = new Color(.8f, .9f, .88f, 1);
            colors.selectedColor = new Color(1.05f, 1.12f, 1.1f, 1);
            colors.disabledColor = new Color(.5f, .56f, .55f, .65f);
            colors.fadeDuration = .12f;
            button.colors = colors;
            image.gameObject.AddComponent<UiButtonFeedback>().primary = primary;
            image.gameObject.AddComponent<UiSoundFeedback>();
            Text(image.transform, "Caption", caption, 22, primary ? Steel : TextColor, Vector2.zero, size - new Vector2(24, 12), TextAlignmentOptions.Center);
            return button;
        }

        static Image Bar(Component parent, string name, Vector2 position, Vector2 size, Color color)
        {
            var track = Panel(parent, name, new Color(Edge.r, Edge.g, Edge.b, .35f), position, size);
            var fill = Panel(track.transform, "Fill", color, Vector2.zero, size);
            var rect = fill.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            fill.type = UnityEngine.UI.Image.Type.Filled;
            fill.fillMethod = UnityEngine.UI.Image.FillMethod.Horizontal;
            fill.fillOrigin = 0;
            return fill;
        }

        static UiMaterialView Material(Component parent, string name, DiveInstruments.Mark mark, Vector2 position, Vector2 size, bool forecast)
        {
            var root = Node(parent, name, position, size);
            var view = root.gameObject.AddComponent<UiMaterialView>();
            view.icon = Image(root, "Icon", Existing(mark), Cyan, new Vector2(-size.x * .5f + 28, 0), new Vector2(34, 34));
            view.caption = Text(root, "Caption", "", 17, Muted, new Vector2(12, 22), new Vector2(size.x - 64, 25));
            view.value = Text(root, "Value", "0", 23, TextColor, new Vector2(12, -5), new Vector2(size.x - 64, 31));
            view.forecast = Text(root, "Forecast", "", 20, Cyan, new Vector2(12, -32), new Vector2(size.x - 64, 28));
            view.forecast.gameObject.SetActive(forecast);
            return view;
        }

        static Slider Slider(Component parent, string name, Vector2 position, Vector2 size, bool reticle = false)
        {
            var root = Node(parent, name, position, size);
            var background = Panel(root, "Track", new Color(Edge.r, Edge.g, Edge.b, .35f), Vector2.zero, new Vector2(size.x, 8), true);
            background.rectTransform.anchorMin = new Vector2(0, .5f);
            background.rectTransform.anchorMax = new Vector2(1, .5f);
            background.rectTransform.offsetMin = new Vector2(0, -4);
            background.rectTransform.offsetMax = new Vector2(0, 4);
            var fillArea = Node(root, "Fill Area", Vector2.zero, size);
            var fill = Panel(fillArea, "Fill", Cyan, Vector2.zero, new Vector2(size.x - 16, 8));
            var handleArea = Node(root, "Handle Area", Vector2.zero, size);
            var handle = Panel(handleArea, "Handle", TextColor, Vector2.zero, new Vector2(20, 32), true);
            Slider slider = reticle ? root.gameObject.AddComponent<UiReticleSlider>() : root.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            slider.minValue = 0;
            slider.maxValue = 1;
            FitSlider(slider);
            root.gameObject.AddComponent<UiSoundFeedback>();
            return slider;
        }

        static void FitSlider(Slider slider)
        {
            FitSliderArea((RectTransform)slider.fillRect.parent, 4);
            FitSliderArea((RectTransform)slider.handleRect.parent, 0);

            var fill = slider.fillRect;
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(slider.normalizedValue, 1);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            slider.handleRect.anchorMin = new Vector2(slider.normalizedValue, 0);
            slider.handleRect.anchorMax = new Vector2(slider.normalizedValue, 1);
            slider.handleRect.sizeDelta = new Vector2(20, 32);
            slider.handleRect.anchoredPosition = Vector2.zero;
            var hit = slider.GetComponent<Image>();
            if (!hit) hit = slider.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, .008f);
            hit.raycastTarget = true;
        }

        static void FitSliderArea(RectTransform area, float halfHeight)
        {
            area.anchorMin = new Vector2(0, .5f);
            area.anchorMax = new Vector2(1, .5f);
            area.offsetMin = new Vector2(10, -halfHeight);
            area.offsetMax = new Vector2(-10, halfHeight);
        }

        static Toggle Toggle(Component parent, string name, Vector2 position, Vector2 size)
        {
            var root = Node(parent, name, position, size);
            var background = Panel(root, "Background", PanelTint, Vector2.zero, size, true);
            var toggle = root.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = background;
            var check = Image(background.transform, "Checkmark", Sprite("Disc"), Cyan, Vector2.zero, new Vector2(18, 18));
            toggle.graphic = check;
            root.gameObject.AddComponent<UiSoundFeedback>();
            return toggle;
        }

        static TMP_Dropdown Dropdown(Component parent, string name, Vector2 position, Vector2 size)
        {
            var image = Panel(parent, name, PanelTint, position, size, true);
            var dropdown = image.gameObject.AddComponent<TMP_Dropdown>();
            dropdown.targetGraphic = image;
            var caption = Text(image.transform, "Caption Text", "", 20, TextColor, Vector2.zero, size - new Vector2(52, 8));
            caption.rectTransform.anchorMin = Vector2.zero;
            caption.rectTransform.anchorMax = Vector2.one;
            caption.rectTransform.offsetMin = new Vector2(14, 4);
            caption.rectTransform.offsetMax = new Vector2(-36, -4);
            dropdown.captionText = caption;
            Image(image.transform, "Arrow", Sprite("Tooth"), Muted, new Vector2(size.x * .5f - 25, 0), new Vector2(18, 18));
            var template = Panel(image.transform, "Template", Steel, new Vector2(0, -size.y * .5f - 130), new Vector2(size.x, 250), true);
            template.type = UnityEngine.UI.Image.Type.Sliced;
            var scroll = template.gameObject.AddComponent<ScrollRect>();
            var viewport = Panel(template.transform, "Viewport", new Color(0, 0, 0, .1f), Vector2.zero, new Vector2(size.x, 250), true);
            viewport.rectTransform.anchorMin = Vector2.zero;
            viewport.rectTransform.anchorMax = Vector2.one;
            viewport.rectTransform.offsetMin = viewport.rectTransform.offsetMax = Vector2.zero;
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = Node(viewport.transform, "Content", Vector2.zero, new Vector2(size.x, 46));
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            var item = Panel(content, "Item", PanelTint, Vector2.zero, new Vector2(size.x, 42), true);
            var toggle = item.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = item;
            var itemLabel = Text(item.transform, "Item Label", "", 20, TextColor, Vector2.zero, new Vector2(size.x - 30, 36));
            toggle.isOn = false;
            dropdown.template = template.rectTransform;
            dropdown.itemText = itemLabel;
            scroll.content = content;
            scroll.viewport = viewport.rectTransform;
            template.gameObject.SetActive(false);
            image.gameObject.AddComponent<UiSoundFeedback>();
            return dropdown;
        }

        static UiSettingRowView Setting(Component parent, string name, Vector2 position, float width)
        {
            var root = Node(parent, name, position, new Vector2(width, 78));
            var view = root.gameObject.AddComponent<UiSettingRowView>();
            var layout = root.gameObject.AddComponent<LayoutElement>();
            layout.preferredWidth = width; layout.minWidth = width; layout.preferredHeight = 78; layout.minHeight = 78;
            view.caption = Text(root, "Caption", name, 20, Muted, new Vector2(-width * .5f + 220, 17), new Vector2(410, 30));
            view.value = Text(root, "Value", "", 21, TextColor, new Vector2(width * .5f - 110, 17), new Vector2(180, 30), TextAlignmentOptions.MidlineRight);
            view.slider = Slider(root, "Slider", new Vector2(0, -19), new Vector2(width - 48, 34));
            view.toggle = Toggle(root, "Toggle", new Vector2(width * .5f - 50, -19), new Vector2(38, 30));
            view.dropdown = Dropdown(root, "Dropdown", new Vector2(0, -19), new Vector2(width - 48, 42));
            root.gameObject.AddComponent<UiSoundFeedback>();
            return view;
        }

        static GameObject Save(GameObject root, string name)
        {
            string path = PrefabFolder + "/" + name + ".prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        static T Nested<T>(GameObject prefab, Component parent, string name) where T : Component
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.transform);
            instance.name = name;
            instance.transform.SetAsLastSibling();
            return instance.GetComponent<T>();
        }

        static Canvas MakeCanvas(Component parent, string name, int order)
        {
            var rect = Node(parent, name, Vector2.zero, Board);
            var canvas = rect.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = rect.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            return canvas;
        }

        static UiAudioController BuildAudio()
        {
            var root = new GameObject("UI Audio");
            var audio = root.AddComponent<UiAudioController>();
            audio.mixer = BuildMixer();
            audio.music = FindGroup(audio.mixer, "Music");
            audio.effects = FindGroup(audio.mixer, "SFX");
            audio.ui = FindGroup(audio.mixer, "UI");
            audio.defaults = AssetDatabase.LoadAssetAtPath<UiSoundSet>(AudioFolder + "/UiSoundSet.asset");
            if (audio.defaults == null)
            {
                audio.defaults = ScriptableObject.CreateInstance<UiSoundSet>();
                AssetDatabase.CreateAsset(audio.defaults, AudioFolder + "/UiSoundSet.asset");
            }
            var source = new GameObject("UI Audio Source", typeof(AudioSource));
            source.transform.SetParent(root.transform, false);
            audio.uiSource = source.GetComponent<AudioSource>();
            audio.uiSource.outputAudioMixerGroup = audio.ui;
            audio.uiSource.playOnAwake = false;
            audio.uiSource.spatialBlend = 0;
            AssignMenuAudio(audio);
            return audio;
        }

        static AudioMixerGroup FindGroup(AudioMixer mixer, string name) => mixer.FindMatchingGroups(name).FirstOrDefault();

        static AudioMixer BuildMixer()
        {
            string path = AudioFolder + "/GameAudio.mixer";
            var type = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.Audio.AudioMixerController", true);
            object controller = AssetDatabase.LoadAssetAtPath<AudioMixer>(path);
            if (controller == null) controller = type.GetMethod("CreateMixerControllerAtPath").Invoke(null, new object[] { path });
            object master = type.GetProperty("masterGroup").GetValue(controller);
            foreach (var name in new[] { "Music", "SFX", "UI" })
            {
                if (FindGroup((AudioMixer)controller, name) != null) continue;
                var group = type.GetMethod("CreateNewGroup").Invoke(controller, new object[] { name, false });
                type.GetMethod("AddChildToParent").Invoke(controller, new[] { group, master });
                ExposeVolume(controller, group, name == "SFX" ? "EffectsVolume" : name == "UI" ? "UiVolume" : "MusicVolume");
            }
            ExposeVolume(controller, master, "MasterVolume");
            EditorUtility.SetDirty((UnityEngine.Object)controller);
            return (AudioMixer)controller;
        }

        static void ExposeVolume(object mixer, object group, string name)
        {
            var pathType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.Audio.AudioGroupParameterPath", true);
            var guid = group.GetType().GetMethod("GetGUIDForVolume").Invoke(group, null);
            var path = Activator.CreateInstance(pathType, group, guid);
            mixer.GetType().GetMethod("AddExposedParameter").Invoke(mixer, new[] { path });
            var exposed = (Array)mixer.GetType().GetProperty("exposedParameters").GetValue(mixer);
            var property = mixer.GetType().GetProperty("exposedParameters");
            for (int i = 0; i < exposed.Length; i++)
            {
                var parameter = exposed.GetValue(i);
                var parameterType = parameter.GetType();
                if (!Equals(parameterType.GetField("guid").GetValue(parameter), guid)) continue;
                parameterType.GetField("name").SetValue(parameter, name);
                exposed.SetValue(parameter, i);
                property.SetValue(mixer, exposed);
                break;
            }
        }
    }
}
