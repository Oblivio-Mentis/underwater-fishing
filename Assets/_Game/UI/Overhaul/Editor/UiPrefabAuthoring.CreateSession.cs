using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI.Editor
{
    public static partial class UiPrefabAuthoring
    {
        [MenuItem("RAID/UI/Install MM-02 Create Session")]
        public static void InstallCreateSession()
        {
            using var edit = new PrefabUtility.EditPrefabContentsScope(PrefabFolder+"/MenuView.prefab");
            var view = edit.prefabContentsRoot.GetComponent<MenuView>();
            if (view.creation) return;
            LoadAuthoringFont();
            AuthorCreateSession(view);
        }

        static void AuthorCreateSession(MenuView view)
        {
            var skin = view.presentation;
            var content = Full(view,"Create Session");
            var page = view.creation = skin.creation = content.gameObject.AddComponent<CreateSessionView>();
            page.group = content.gameObject.AddComponent<CanvasGroup>();
            var brand = Full(view,"Title and selection");
            skin.brand = brand.gameObject.AddComponent<CanvasGroup>();
            skin.brand.blocksRaycasts = false;
            skin.main.transform.Find("FISH OR").SetParent(brand,false);
            skin.main.transform.Find("BE FISHED").SetParent(brand,false);
            skin.marker.SetParent(brand,false);
            var label = Text(content,"Code label",UiText.SessionCode,31,new Color(.84f,.90f,.91f),Vector2.zero,new Vector2(585,52));
            SetPoint(label.rectTransform,.073f,.578f,new Vector2(585,52));
            var row = Node(content,"Lobby ID",Vector2.zero,new Vector2(620,60));
            SetPoint(row,.073f,.516f,new Vector2(620,60));
            page.code=Text(row,"Code",UiText.PreparingSession,38,Color.white,Vector2.zero,new Vector2(600,60));
            SetPoint(page.code.rectTransform,0,.5f,new Vector2(600,60));
            page.code.textWrappingMode=TextWrappingModes.NoWrap;
            page.code.overflowMode=TextOverflowModes.Overflow;

            var hit=Image(row,"Copy lobby ID",null,Color.clear,Vector2.zero,new Vector2(56,60),true);
            SetPoint(hit.rectTransform,0,.5f,new Vector2(56,60));
            page.copy=hit.gameObject.AddComponent<Button>();
            var iconRect=Node(hit,"Copy glyph",Vector2.zero,new Vector2(22,24),new Vector2(.31f,.5f));
            page.icon=iconRect.gameObject.AddComponent<CopyCodeIcon>();
            page.icon.raycastTarget=false;
            page.copy.targetGraphic=page.icon;
            var colors=page.copy.colors;
            colors.normalColor=new Color(.8f,.88f,.9f);
            colors.selectedColor=colors.highlightedColor=Color.white;
            page.copy.colors=colors;

            MainMenuChoice Choice(string name,string text,float y)
            {
                var choice=Object.Instantiate(skin.choices[0],content);
                choice.name=name;
                choice.caption.text=choice.halo.text=text;
                SetPoint((RectTransform)choice.transform,.073f,y,new Vector2(420,65));
                return choice;
            }
            page.enter=Choice("Enter game",UiText.EnterSession,.378f);
            page.back=Choice("Back",UiText.MenuBack,.305f);
            void Nav(Button button,Button up,Button down)
            {
                var nav=button.navigation;
                nav.mode=Navigation.Mode.Explicit;
                nav.selectOnUp=up; nav.selectOnDown=down;
                nav.selectOnLeft=nav.selectOnRight=null;
                button.navigation=nav;
            }
            Nav(page.copy,page.back.button,page.enter.button);
            Nav(page.enter.button,page.copy,page.back.button);
            Nav(page.back.button,page.enter.button,page.copy);
            page.group.alpha=0;
            content.gameObject.SetActive(false);
        }
    }
}
