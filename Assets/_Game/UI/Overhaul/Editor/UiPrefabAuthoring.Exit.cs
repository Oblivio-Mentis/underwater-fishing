using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI.Editor
{
    public static partial class UiPrefabAuthoring
    {
        [MenuItem("RAID/UI/Install MM-06 Exit Confirmation")]
        public static void InstallExitDialog()
        {
            using var edit=new PrefabUtility.EditPrefabContentsScope(PrefabFolder+"/MenuView.prefab");
            var view=edit.prefabContentsRoot.GetComponent<MenuView>();
            if(view.exitDialog)return;
            LoadAuthoringFont();
            AuthorExitDialog(view);
        }

        static void AuthorExitDialog(MenuView view)
        {
            var root=Full(view,"Exit confirmation");
            var dialog=view.exitDialog=root.gameObject.AddComponent<MainMenuExitDialog>();
            dialog.fade=root.gameObject.AddComponent<CanvasGroup>();
            dialog.background=Full(root,"Live menu blur").gameObject.AddComponent<RawImage>();
            dialog.blurShader=AssetDatabase.LoadAssetAtPath<Shader>(KrakenArt+"ExitBlur.shader");
            dialog.layout=Node(root,"Safe layout",Vector2.zero,new Vector2(1920,1080));
            var title=dialog.question=Text(dialog.layout,"Question",UiText.MenuQuitTitle,80,Color.white,new Vector2(0,130),new Vector2(1560,120),TextAlignmentOptions.Center);
            title.raycastTarget=false;
            MainMenuChoice Row(string name,string text,float y)
            {
                var row=Object.Instantiate(view.presentation.choices[0],dialog.layout);
                row.name=name;row.presentation=null;
                var r=(RectTransform)row.transform;
                r.anchorMin=r.anchorMax=r.pivot=new Vector2(.5f,.5f);
                r.anchoredPosition=new Vector2(72,y);r.sizeDelta=new Vector2(334,96);
                foreach(var t in new[]{row.caption,row.halo}){
                    t.text=text;t.fontSize=59;t.color=Color.white;
                    t.rectTransform.sizeDelta=new Vector2(334,92);
                }
                row.halo.alpha=.13f;
                return row;
            }
            dialog.stay=Row("Stay",UiText.StayInGame,0);
            dialog.quit=Row("Quit",UiText.ConfirmMainExit,-108);
            foreach(var row in new[]{dialog.stay,dialog.quit}){
                Button other=(row==dialog.stay?dialog.quit:dialog.stay).button;
                row.button.navigation=new Navigation{mode=Navigation.Mode.Explicit,selectOnUp=other,selectOnDown=other};
            }
            dialog.marker=Node(dialog.layout,"Selection",new Vector2(-151,0),new Vector2(6,70));
            // The broad low-alpha strips surround a sharp, stationary-width white core.
            for(int i=6;i>=0;i--){
                var g=Image(dialog.marker,i==0?"Core":"Glow "+i,view.presentation.marker.GetComponent<Image>().sprite,
                    new Color(1,1,1,i==0?1f:.067f),Vector2.zero,new Vector2(6+3*i,70+2*i));
                g.type=UnityEngine.UI.Image.Type.Sliced;g.raycastTarget=false;
            }
            root.gameObject.SetActive(false);
        }
    }
}
