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
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<MenuView>().campaignSelection;
            if (existing && existing.slotGroup) return;
            using var edit = new PrefabUtility.EditPrefabContentsScope(path);
            var view = edit.prefabContentsRoot.GetComponent<MenuView>();
            LoadAuthoringFont();
            if (view.campaignSelection) AuthorCampaignSlots(view);
            else AuthorCampaignSelection(view);
        }

        static void AuthorCampaignSelection(MenuView view)
        {
            var skin = view.presentation;
            var content = Full(view, "Campaign Selection");
            var page = view.campaignSelection = skin.campaignSelection = content.gameObject.AddComponent<CampaignSelectionView>();
            page.group = content.gameObject.AddComponent<CanvasGroup>();
            page.newGame = CampaignChoice(skin, content, "New game", UiText.CampaignNew, .540f);
            page.continueGame = CampaignChoice(skin, content, "Continue", UiText.CampaignContinue, .4666f);
            page.back = CampaignChoice(skin, content, "Back", UiText.MenuBack, .339f);
            page.status = Text(content, "Campaign status", "", 20, new Color(.67f, .74f, .77f), Vector2.zero,
                new Vector2(520, 52), TextAlignmentOptions.MidlineLeft);
            SetPoint(page.status.rectTransform, .073f, .404f, new Vector2(520, 52));
            page.status.raycastTarget = false;
            HideCampaignPage(page.group);
            AuthorCampaignSlots(view);
        }

        static void AuthorCampaignSlots(MenuView view)
        {
            var page = view.campaignSelection;
            var skin = view.presentation;
            var actions = (RectTransform)page.transform;
            page.slotTitle = CampaignLabel(actions, "Selected slot", .073f, .604f, 27);
            var content = Full(view, "Campaign Slots");
            page.slotGroup = content.gameObject.AddComponent<CanvasGroup>();
            page.slots = new MainMenuChoice[CampaignSave.SlotCount];
            page.slotStatuses = new TMP_Text[CampaignSave.SlotCount];
            for (int i = 0; i < page.slots.Length; i++)
            {
                var name = UiText.CampaignSlot(i + 1);
                float y = .540f - .0734f * i;
                page.slots[i] = CampaignChoice(skin, content, "Slot " + (i + 1), name, y, 210);
                page.slotStatuses[i] = CampaignLabel(content, "Slot status " + (i + 1), .193f, y, 23);
            }
            page.slotsBack = CampaignChoice(skin, content, "Back from slots", UiText.MenuBack, .3198f);
            HideCampaignPage(page.slotGroup);
        }

        static MainMenuChoice CampaignChoice(MainMenuPresentation skin, Transform parent, string name, string text, float y, float width = 420)
        {
            var choice = Object.Instantiate(skin.choices[0], parent);
            choice.name = name;
            choice.caption.text = choice.halo.text = text;
            SetPoint((RectTransform)choice.transform, .072f, y, new Vector2(width, 65));
            return choice;
        }

        static TMP_Text CampaignLabel(Transform parent, string name, float x, float y, int size)
        {
            var dimensions = new Vector2(520, 45);
            var label = Text(parent, name, "", size, new Color(.67f, .74f, .77f), Vector2.zero, dimensions, TextAlignmentOptions.MidlineLeft);
            SetPoint(label.rectTransform, x, y, dimensions);
            label.raycastTarget = false;
            return label;
        }

        static void HideCampaignPage(CanvasGroup group)
        {
            group.alpha = 0;
            group.interactable = group.blocksRaycasts = false;
            group.gameObject.SetActive(false);
        }
    }
}
