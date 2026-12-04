using TMPro;
using UnityEditor;
using UnityEngine;

namespace Raid.UI.Editor
{
    public static partial class UiPrefabAuthoring
    {
        [MenuItem("RAID/UI/Install DEMO-06 Campaign Selection")]
        public static void InstallCampaignSelection()
        {
            string path = PrefabFolder + "/MenuView.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<MenuView>().campaignSelection) return;
            using var edit = new PrefabUtility.EditPrefabContentsScope(path);
            var view = edit.prefabContentsRoot.GetComponent<MenuView>();
            if (view.campaignSelection) return;
            LoadAuthoringFont();
            AuthorCampaignSelection(view);
        }

        static void AuthorCampaignSelection(MenuView view)
        {
            var skin = view.presentation;
            var content = Full(view, "Campaign Selection");
            var page = view.campaignSelection = skin.campaignSelection = content.gameObject.AddComponent<CampaignSelectionView>();
            page.group = content.gameObject.AddComponent<CanvasGroup>();

            MainMenuChoice Choice(string name, string text, float y)
            {
                var choice = Object.Instantiate(skin.choices[0], content);
                choice.name = name;
                choice.caption.text = choice.halo.text = text;
                SetPoint((RectTransform)choice.transform, .072f, y, new Vector2(420, 65));
                return choice;
            }

            page.newGame = Choice("New game", UiText.CampaignNew, .540f);
            page.continueGame = Choice("Continue", UiText.CampaignContinue, .4666f);
            page.back = Choice("Back", UiText.MenuBack, .339f);
            page.status = Text(content, "Campaign status", "", 20, new Color(.67f, .74f, .77f), Vector2.zero,
                new Vector2(520, 52), TextAlignmentOptions.MidlineLeft);
            SetPoint(page.status.rectTransform, .073f, .404f, new Vector2(520, 52));
            page.status.raycastTarget = false;
            page.group.alpha = 0;
            page.group.interactable = page.group.blocksRaycasts = false;
            content.gameObject.SetActive(false);
        }
    }
}
