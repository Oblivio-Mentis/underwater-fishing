using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI.Editor
{
    public static partial class UiPrefabAuthoring
    {
        public static void ApplyCatalogArt()
        {
            LoadAuthoringFont();
            foreach (var name in new[] { "FishTile", "TerminalView" })
            {
                string path = PrefabFolder + "/" + name + ".prefab";
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (root.TryGetComponent<UiFishTileView>(out var tile)) StyleCatalogTile(tile);
                    else StyleCatalog(root.GetComponent<TerminalView>());
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
        }

        static void StyleCatalog(TerminalView view)
        {
            var page = view.catalogPage;
            var field = page.Find("Glass field") ?? Full(page, "Glass field");
            field.SetAsFirstSibling();
            var ground = field.GetComponent<ReservoirCardGround>() ?? field.gameObject.AddComponent<ReservoirCardGround>();
            ground.raycastTarget = false;
            ground.baseInk = Hex("18323C"); ground.lightInk = Hex("376D70");
            string[] symbols = { "MarkBiomass", "MarkChitin", "MarkScrap", "MarkElectronics", "MarkSatiety" };
            for (int i = 0; i < view.catalogMaterials.Length; i++)
            {
                var cell = view.catalogMaterials[i];
                Place(cell, -458 + 229*i, 320, 222, 97);
                cell.transform.Find("Column rule")?.gameObject.SetActive(false);
                Place(cell.icon, -86, 7, 40, 40);
                cell.icon.sprite = ReservoirSprite(symbols[i]);
                cell.icon.color = Hex("C9DDD6");
                CardType(cell.caption, 25, 30, 165, 30, 22, TextAlignmentOptions.MidlineLeft, Hex("BCD0CA"));
                CardType(cell.value, 25, -2, 165, 37, 31, TextAlignmentOptions.MidlineLeft, Hex("F0F6ED"), FontWeight.Bold);
                CardType(cell.forecast, 25, -33, 166, 29, 21, TextAlignmentOptions.MidlineLeft,
                    i == 4 ? Hex("E2C99C") : Hex("A6EEDE"), FontWeight.Medium);
                cell.caption.text = ReservoirCardArt.ResourceNames[i];
            }
            CardRule(page, "Resource rule", 260, .32f, 1.2f);
            Place(view.catalogScroll, 0,-55,1146,613);
            var scroll = view.catalogScroll;
            scroll.viewport.GetComponent<Image>().color = Color.clear;
            scroll.viewport.offsetMax = new Vector2(-13, 0);
            scroll.verticalScrollbar.GetComponent<Image>().color = new Color(.57f,.69f,.68f,.09f);
            scroll.verticalScrollbar.targetGraphic.color = new Color(.78f,.89f,.85f,.64f);
            var grid = view.gridContent.GetComponent<GridLayoutGroup>();
            grid.childAlignment = TextAnchor.UpperLeft;
            grid.padding = new RectOffset(2, 2, 3, 5);
            grid.spacing = new Vector2(9,9);
            grid.constraintCount = 3;
            grid.cellSize = view.compactTile = new Vector2(370, 224);
            view.featuredTile = new Vector2(559, 298);
            CardType(view.emptyState, 0,-45,730,80,31,TextAlignmentOptions.Center,Hex("B2CBC7"));
        }

        static void StyleCatalogTile(UiFishTileView tile)
        {
            var face = tile.background;
            face.sprite = null;
            face.type = UnityEngine.UI.Image.Type.Simple;
            face.color = new Color(.32f,.48f,.49f,.24f);
            tile.button.transition = Selectable.Transition.None;
            var target = tile.GetComponent<InstrumentTarget>();
            tile.rim = target.frame ? target.frame : face.GetComponentInChildren<InstrumentFrame>(true);
            target.art = null; target.label = null; target.frame = tile.rim; target.enabled = false;
            var rim = tile.rim;
            rim.color = Hex("D7EFE5"); rim.fill = 0; rim.stroke = 1.45f; rim.halo = 1.45f; rim.corner = 10;
            rim.raycastTarget = false; rim.enabled = false;
            var icon = tile.icon;
            icon.type = UnityEngine.UI.Image.Type.Simple; icon.preserveAspect = true; icon.color = Color.white;
            icon.raycastTarget = false;
            icon.rectTransform.anchorMin = Vector2.zero; icon.rectTransform.anchorMax = Vector2.one;
            icon.rectTransform.offsetMin = new Vector2(13, 49); icon.rectTransform.offsetMax = new Vector2(-13,-7);
            var shadow = icon.GetComponent<Shadow>() ?? icon.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(.82f,.95f,.91f,.14f); shadow.effectDistance = new Vector2(.9f,-.8f);
            var overlay = icon.transform.Find("Plate light") ?? Full(icon,"Plate light");
            tile.glint = overlay.GetComponent<ReservoirPlateGlint>() ?? overlay.gameObject.AddComponent<ReservoirPlateGlint>();
            tile.glint.portrait = icon; tile.glint.raycastTarget = false;
            tile.glint.color = new Color(1,1,1,.65f); tile.glint.enabled = false;
            tile.ink = tile.GetComponent<CanvasGroup>() ?? tile.gameObject.AddComponent<CanvasGroup>();
            CardType(tile.caption, 0,0,240,40,26,TextAlignmentOptions.MidlineLeft,Hex("BED5D0"),FontWeight.Medium);
            var name = tile.caption.rectTransform;
            name.anchorMin = Vector2.zero; name.anchorMax = Vector2.right;
            name.offsetMin = new Vector2(18,9); name.offsetMax = new Vector2(-92,51);
            CardType(tile.count, 0,0,88,45,38,TextAlignmentOptions.MidlineRight, Hex("E2EFE6"), FontWeight.Bold);
            var count = tile.count.rectTransform;
            count.anchorMin = count.anchorMax = Vector2.right;
            count.pivot = new Vector2(1,.5f); count.anchoredPosition = new Vector2(-17,31);
            var assigned = tile.selectionFill;
            assigned.sprite = Sprite("RoundedSurface"); assigned.raycastTarget = false; assigned.preserveAspect = false;
            assigned.type = UnityEngine.UI.Image.Type.Filled;
            assigned.fillMethod = UnityEngine.UI.Image.FillMethod.Horizontal;
            assigned.fillOrigin = 0; assigned.color = new Color(.65f,.91f,.82f,.56f);
            assigned.rectTransform.anchorMin = Vector2.zero; assigned.rectTransform.anchorMax = Vector2.right;
            assigned.rectTransform.offsetMin = new Vector2(17,5); assigned.rectTransform.offsetMax = new Vector2(-17,7);
        }
    }
}
