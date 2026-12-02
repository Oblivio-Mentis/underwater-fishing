using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI.Editor
{
    public static partial class UiPrefabAuthoring
    {
        [MenuItem("RAID/UI/Install MM-03 Join Session")]
        public static void InstallJoinSession()
        {
            using var edit=new PrefabUtility.EditPrefabContentsScope(PrefabFolder+"/MenuView.prefab");
            var view=edit.prefabContentsRoot.GetComponent<MenuView>();
            if (view.joining) return;
            LoadAuthoringFont();
            AuthorJoinSession(view);
        }

        static void AuthorJoinSession(MenuView view)
        {
            var skin=view.presentation;
            var content=Full(view,"Join Session");
            var page=view.joining=skin.joining=content.gameObject.AddComponent<JoinSessionView>();
            page.group=content.gameObject.AddComponent<CanvasGroup>();
            MainMenuChoice Choice(string name,string text,float y)
            {
                var choice=Object.Instantiate(skin.choices[0],content);
                choice.name=name;
                choice.caption.text=choice.halo.text=text;
                SetPoint((RectTransform)choice.transform,.073f,y,new Vector2(420,65));
                return choice;
            }
            page.steam=Choice("Enable Steam",UiText.MenuSteamEnable,.583f);
            page.connect=Choice("Join lobby",UiText.JoinAction,.343f);
            page.back=Choice("Back",UiText.MenuBack,.270f);
            var label=Text(content,"Code label",UiText.SessionCode,31,new Color(.84f,.90f,.91f),Vector2.zero,new Vector2(565,48));
            SetPoint(label.rectTransform,.073f,.496f,new Vector2(565,48));

            var code=page.code=UiKit.Input(content,"Lobby ID","",UiText.JoinHint);
            var rect=(RectTransform)code.transform;
            rect.anchorMin=new Vector2(.071f,.404f); rect.anchorMax=new Vector2(.291f,.466f);
            rect.offsetMin=rect.offsetMax=Vector2.zero;
            code.GetComponent<Image>().color=Color.clear;
            code.transition=Selectable.Transition.None;
            code.lineType=TMP_InputField.LineType.SingleLine;
            code.contentType=TMP_InputField.ContentType.Standard;
            code.characterLimit=0;
            code.restoreOriginalTextOnEscape=false;
            code.customCaretColor=true; code.caretColor=Color.white;
            code.selectionColor=new Color(.69f,.88f,.92f,.40f);
            code.caretWidth=2;
            var nav=code.navigation;
            nav.mode=Navigation.Mode.Explicit;
            code.navigation=nav;
            var border=Full(code,"Focus outline");
            border.SetAsFirstSibling();
            page.frame=border.gameObject.AddComponent<JoinCodeFrame>();
            page.frame.raycastTarget=false;
            var viewport=code.textViewport;
            viewport.offsetMin=new Vector2(19,5);viewport.offsetMax=new Vector2(-19,-5);
            code.fontAsset=font;code.pointSize=31;
            foreach(var text in new[]{code.textComponent,(TMP_Text)code.placeholder}){
                text.font=font;text.fontSize=31;text.alignment=TextAlignmentOptions.MidlineLeft;
                text.textWrappingMode=TextWrappingModes.NoWrap;
                text.overflowMode=TextOverflowModes.Overflow;
                text.color=text==code.textComponent ? Color.white : new Color(.69f,.78f,.80f,.63f);
            }
            page.message=Text(content,"Connection feedback","",22,new Color(.89f,.92f,.93f),Vector2.zero,new Vector2(585,32));
            SetPoint(page.message.rectTransform,.073f,.383f,new Vector2(585,32));
            code.gameObject.AddComponent<UiSoundFeedback>();
            page.group.alpha=0;content.gameObject.SetActive(false);
        }
    }
}
