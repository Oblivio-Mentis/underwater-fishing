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
        [MenuItem("RAID/UI/Install MM-04 audio")]
        public static void InstallSettingsAudio()
        {
            using var edit=new PrefabUtility.EditPrefabContentsScope(PrefabFolder+"/UiRoot.prefab");
            AssignMenuAudio(edit.prefabContentsRoot.GetComponent<UiRoot>().audio);
            AssetDatabase.SaveAssets();
        }
        static void AssignMenuAudio(UiAudioController audio)
        {
            audio.score=AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder+"/Pelagic nocturne.wav");
            audio.defaults.click=AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder+"/Menu touch.wav");
            EditorUtility.SetDirty(audio.defaults);
        }
        [MenuItem("RAID/UI/Install MM-04 Settings")]
        public static void InstallSettings()
        {
            using var edit=new PrefabUtility.EditPrefabContentsScope(PrefabFolder+"/MenuView.prefab");
            var view=edit.prefabContentsRoot.GetComponent<MenuView>();
            if(view.settings){
                foreach(var glyph in view.settings.GetComponentsInChildren<SettingsGlyph>(true))
                    if(!glyph.TryGetComponent<CanvasRenderer>(out _))glyph.gameObject.AddComponent<CanvasRenderer>();
                return;
            }
            LoadAuthoringFont();
            var legacy=System.Array.IndexOf(view.pageKeys,UiPage.Settings);
            if(legacy>=0){
                Object.DestroyImmediate(view.pages[legacy].gameObject);
                var keys=new List<UiPage>(view.pageKeys);keys.RemoveAt(legacy);view.pageKeys=keys.ToArray();
                var pages=new List<RectTransform>(view.pages);pages.RemoveAt(legacy);view.pages=pages.ToArray();
            }
            AuthorSettings(view);
        }

        static TMP_FontAsset SettingsFont()
        {
            const string dir="Assets/_Game/UI/Overhaul/Fonts/", path=dir+"Lato-Light-Settings.asset";
            var asset=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if(asset)return asset;
            asset=TMP_FontAsset.CreateFontAsset(AssetDatabase.LoadAssetAtPath<Font>(dir+"Lato-Light.ttf"),90,9,GlyphRenderMode.SDFAA,512,512,AtlasPopulationMode.Dynamic,false);
            string glyphs=UiText.SettingsHeading+UiText.PictureGroup+UiText.SoundGroup+UiText.CameraGroup+UiText.ExtraGroup+" ";
            if(!asset.TryAddCharacters(glyphs,out string missing))throw new System.Exception("Settings typeface missing "+missing);
            asset.atlasPopulationMode=AtlasPopulationMode.Static;AssetDatabase.CreateAsset(asset,path);
            AssetDatabase.AddObjectToAsset(asset.material,asset);
            foreach(var atlas in asset.atlasTextures)AssetDatabase.AddObjectToAsset(atlas,asset);
            EditorUtility.SetDirty(asset);return asset;
        }
        // Positions follow the approved 1920 × 1080 layout, measured from its upper-left corner.
        static void At(RectTransform rect,float x,float y,float width,float height)
        {
            rect.anchorMin=rect.anchorMax=new Vector2(0,1);rect.pivot=new Vector2(0,.5f);
            rect.anchoredPosition=new Vector2(x,-y);rect.sizeDelta=new Vector2(width,height);
        }
        static void AuthorSettings(MenuView view)
        {
            var skin=view.presentation;
            var titles=Full(skin.brand,"Game title");skin.titles=titles.gameObject.AddComponent<CanvasGroup>();
            skin.brand.transform.Find("FISH OR").SetParent(titles,false);
            skin.brand.transform.Find("BE FISHED").SetParent(titles,false);
            var root=Full(view,"Settings");var page=view.settings=skin.settings=root.gameObject.AddComponent<SettingsPage>();
            page.group=root.gameObject.AddComponent<CanvasGroup>();
            var form=page.form=Node(root,"Settings layout",Vector2.zero,new Vector2(1920,1080));
            form.anchorMin=form.anchorMax=form.pivot=new Vector2(0,.5f);
            var paper=Panel(form,"Pause surface",UiTheme.Panel,Vector2.zero,Vector2.zero);
            At(paper.rectTransform,78,540,925,1042);page.pauseSurface=paper.gameObject;
            var thin=SettingsFont();
            var ink=new Color(.83f,.91f,.92f);
            TMP_Text Label(Component parent,string name,string text,float size,float x,float y,float w,TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft)
            {
                var t=Text(parent,name,text,size,ink,Vector2.zero,new Vector2(w,size*1.52f),align);
                t.enableAutoSizing=false;t.textWrappingMode=TextWrappingModes.NoWrap;
                At(t.rectTransform,x,y,w,size*1.52f);t.raycastTarget=false;return t;
            }
            page.heading=Label(form,"Heading",UiText.SettingsHeading,59,132,107,800);
            page.heading.font=thin;page.heading.characterSpacing=7;page.heading.color=Color.white;
            var vp=Node(form,"Scrollable settings",Vector2.zero,Vector2.zero);
            At(vp,130,526,841,734);vp.gameObject.AddComponent<RectMask2D>();
            var hit=vp.gameObject.AddComponent<Image>();hit.color=Color.clear;
            var scroll=page.scroll=vp.gameObject.AddComponent<ScrollRect>();scroll.viewport=vp;
            scroll.horizontal=false;scroll.vertical=true;scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=47;scroll.decelerationRate=.08f;
            var content=scroll.content=Node(vp,"Rows",Vector2.zero,new Vector2(841,1210));
            content.anchorMin=content.anchorMax=content.pivot=new Vector2(0,1);content.anchoredPosition=Vector2.zero;
            void Group(string text,float y){
                var t=Label(content,text,text,22,6,y-159,810);t.font=thin;t.characterSpacing=9;t.color=new Color(.75f,.84f,.85f);
            }
            Group(UiText.PictureGroup,194);Group(UiText.SoundGroup,467);Group(UiText.CameraGroup,691);Group(UiText.ExtraGroup,947);
            int[] heights={243,294,346,397,515,566,617,741,792,843,997,1048,1099,1150,1201};
            page.rows=new UiSettingRowView[heights.Length];
            ColorBlock colors=ColorBlock.defaultColorBlock;colors.normalColor=new Color(.79f,.89f,.9f);
            colors.highlightedColor=colors.selectedColor=Color.white;colors.pressedColor=new Color(.86f,.99f,1);
            colors.disabledColor=new Color(.51f,.62f,.63f,.38f);colors.fadeDuration=.09f;
            for(int i=0;i<heights.Length;i++){
                var r=Node(content,UiText.SettingLabels[i],Vector2.zero,Vector2.zero);At(r,0,heights[i]-159,840,48);
                var row=page.rows[i]=r.gameObject.AddComponent<UiSettingRowView>();
                row.caption=Label(r,"Label",UiText.SettingLabels[i],29,6,24,414);
                if(i==12)row.caption.fontSize=26;
                if(i<4 || i==14){
                    Button Arrow(bool right){
                        var h=Image(r,right?"Next":"Previous",null,Color.clear,Vector2.zero,Vector2.zero,true);
                        At(h.rectTransform,right?759:392,24,60,48);var icon=Full(h,"Chevron").gameObject.AddComponent<SettingsGlyph>();
                        icon.right=right;icon.raycastTarget=false;var b=h.gameObject.AddComponent<Button>();b.targetGraphic=icon;b.colors=colors;
                        h.gameObject.AddComponent<UiSoundFeedback>();return b;
                    }
                    row.previous=Arrow(false);row.next=Arrow(true);
                    row.value=Label(r,"Value","",29,453,24,304,TextAlignmentOptions.Midline);
                }else{
                    var h=Image(r,"Slider",null,Color.clear,Vector2.zero,Vector2.zero,true);At(h.rectTransform,411,24,312,48);
                    var slide=row.slider=h.gameObject.AddComponent<Slider>();slide.colors=colors;
                    var track=Node(h,"Track",Vector2.zero,Vector2.zero);UiKit.Fill(track);track.offsetMin=new Vector2(10,0);track.offsetMax=new Vector2(-10,0);
                    var line=Image(track,"Track line",null,new Color(.50f,.65f,.67f,.55f),Vector2.zero,Vector2.zero);
                    line.rectTransform.anchorMin=new Vector2(0,.5f);line.rectTransform.anchorMax=new Vector2(1,.5f);
                    line.rectTransform.sizeDelta=new Vector2(0,2.5f);
                    var filled=Full(line,"Fill").gameObject.AddComponent<Image>();filled.color=new Color(.90f,.96f,.97f);filled.raycastTarget=false;
                    var handle=Node(track,"Handle",Vector2.zero,new Vector2(21,0));var glyph=handle.gameObject.AddComponent<SettingsGlyph>();glyph.knob=true;glyph.raycastTarget=false;
                    slide.fillRect=filled.rectTransform;slide.handleRect=handle;slide.targetGraphic=glyph;slide.wholeNumbers=true;
                    h.gameObject.AddComponent<UiSoundFeedback>();
                    row.value=Label(r,"Value","",29,719,24,83,TextAlignmentOptions.MidlineRight);
                }
            }
            MainMenuChoice Choice(Component parent,string name,string text,float x,float y,float width){
                var c=Object.Instantiate(skin.choices[0],parent.transform);c.name=name;c.caption.text=c.halo.text=text;
                At((RectTransform)c.transform,x,y,width,58);
                foreach(var t in new[]{c.caption,c.halo}){t.fontSize=33;t.rectTransform.sizeDelta=new Vector2(width,56);}
                return c;
            }
            page.back=Choice(form,"Back",UiText.MenuBack,136,967,230);page.apply=Choice(form,"Apply",UiText.ApplyChanges,750,967,257);
            var restore=Label(content,"Reset",UiText.MenuRestore,29,6,1121,730);restore.raycastTarget=true;
            page.reset=restore.gameObject.AddComponent<Button>();page.reset.targetGraphic=restore;page.reset.colors=colors;
            page.group.alpha=0;root.gameObject.SetActive(false);
        }
    }
}
