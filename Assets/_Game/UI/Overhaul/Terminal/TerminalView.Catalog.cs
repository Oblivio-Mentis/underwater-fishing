using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed partial class TerminalView
    {
        readonly Dictionary<string, UiFishTileView> catalogTiles = new();
        readonly List<string> arrivals = new();
        float scrollPixels, selectedOffset;
        bool catalogColumnsChosen;

        internal UiFishTileView TutorialFishTile(bool forFeed = false)
        {
            UiFishTileView nearest = null;
            float distance = float.PositiveInfinity;
            foreach (var species in speciesOrder)
            {
                if (!stockBySpecies.TryGetValue(species,out var counts) || counts.available <= 0) continue;
                if (forFeed && (counts.available == counts.assigned ||
                    !App.Context.View.tank.Exists(f => f.species == species && App.Context.World.LocalCanPlan(f) && RaidWorld.CanRoute(f,CatchDestination.Feed)))) continue;
                var tile = catalogTiles[species];
                float height = Mathf.Abs(ViewportHeightOf(tile) - catalogScroll.viewport.rect.center.y);
                if (height >= distance) continue;
                nearest = tile;
                distance = height;
            }
            return nearest;
        }

        TMP_Text laneReadout;

        void PrepareLaneReadout()
        {
            if (laneReadout) return;
            var scroll = (RectTransform)catalogScroll.transform;
            // Keep the material strip and the fish cards in their existing world-space canvas.
            const float headerHeight = 102f;
            float top = scroll.anchoredPosition.y + scroll.rect.height * .5f;
            laneReadout = Instantiate(emptyState, catalogPage);
            laneReadout.name = "Processing lanes";
            laneReadout.alignment = TextAlignmentOptions.MidlineLeft;
            laneReadout.enableAutoSizing = false;
            laneReadout.fontSize = 23;
            laneReadout.raycastTarget = false;
            laneReadout.rectTransform.sizeDelta = new Vector2(scroll.rect.width - 16, headerHeight - 4);
            laneReadout.rectTransform.anchoredPosition = new Vector2(scroll.anchoredPosition.x, top - headerHeight * .5f);
            laneReadout.gameObject.SetActive(true);
            scroll.sizeDelta -= new Vector2(0, headerHeight);
            scroll.anchoredPosition -= new Vector2(0, headerHeight * .5f);
        }

        void RefreshCatalog()
        {
            PrepareLaneReadout();
            var world = App.Context.World;
            Set(laneReadout, ProcessingReadout.Summary(world) + "\n" + ProcessingReadout.Lanes(world, true));
            stockBySpecies.Clear();
            if (!App.Tutorial || !App.Tutorial.ReservoirIntroOnly)
            {
                foreach (var item in App.Context.View.tank)
                {
                    if (item == null || item.IsSalvage || string.IsNullOrEmpty(item.species) || world.IsInFishPipe(item.id)) continue;
                    stockBySpecies.TryGetValue(item.species, out var counts);
                    counts.physical++;
                    if (world.LocalCanPlan(item))
                    {
                        counts.available++;
                        if (world.InLocalDraft(item)) counts.assigned++;
                    }
                    stockBySpecies[item.species] = counts;
                }
            }

            // Keep each live button bound to its species, even if another player's catch arrives during a press.
            for (int i = speciesOrder.Count - 1; i >= 0; i--)
            {
                string key = speciesOrder[i];
                if (stockBySpecies.ContainsKey(key)) continue;
                Active(catalogTiles[key], false);
                catalogTiles.Remove(key);
                speciesOrder.RemoveAt(i);
            }
            arrivals.Clear();
            foreach (var key in stockBySpecies.Keys)
                if (!catalogTiles.ContainsKey(key)) arrivals.Add(key);
            if (arrivals.Count > 0)
            {
                arrivals.Sort((a,b) => string.Compare(ReelReadout.Species(a), ReelReadout.Species(b), StringComparison.CurrentCulture));
                if (!catalogColumnsChosen)
                {
                    var grid = gridContent.GetComponent<GridLayoutGroup>();
                    bool sparse = stockBySpecies.Count <= 2;
                    grid.constraintCount = sparse ? 2 : 3;
                    grid.cellSize = sparse ? featuredTile : compactTile;
                    catalogColumnsChosen = true;
                }
                foreach (string key in arrivals)
                {
                    var tile = tiles.Find(t => !t.gameObject.activeSelf);
                    if (!tile)
                    {
                        tile = Instantiate(tilePrefab, gridContent);
                        var control = tile;
                        tile.button.onClick.AddListener(() => OpenCard(control.species));
                        tiles.Add(tile);
                    }
                    var mark = DiveInstruments.CatchMark(key);
                    tile.BindSpecies(key, cardArt.Illustration(mark));
                    tile.transform.SetAsLastSibling();
                    speciesOrder.Add(key);
                    catalogTiles.Add(key, tile);
                    Active(tile, true);
                    tile.Reveal(.022f * Mathf.Min(speciesOrder.Count - 1, 5));
                }
            }
            foreach (string key in speciesOrder)
            {
                var value = stockBySpecies[key];
                var tile = catalogTiles[key];
                tile.SetStock(value.physical, value.assigned);
                tile.button.interactable = true;
            }
            if (speciesOrder.Count == 0) catalogColumnsChosen = false;
            Active(emptyState, speciesOrder.Count == 0);
            Set(emptyState, UiText.EmptyReservoir);
        }

        float ViewportHeightOf(UiFishTileView tile)
        {
            var rect = (RectTransform)tile.transform;
            return catalogScroll.viewport.InverseTransformPoint(rect.TransformPoint(rect.rect.center)).y;
        }
        void RestoreCatalogPosition(string key)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(gridContent);
            catalogScroll.StopMovement();
            float limit = Mathf.Max(0, gridContent.rect.height - catalogScroll.viewport.rect.height);
            var position = gridContent.anchoredPosition;
            position.y = Mathf.Clamp(scrollPixels, 0, limit);
            gridContent.anchoredPosition = position;
            if (!catalogTiles.TryGetValue(key, out var tile)) return;
            position.y = Mathf.Clamp(position.y + selectedOffset - ViewportHeightOf(tile), 0, limit);
            gridContent.anchoredPosition = position;
            tile.Recall();
        }
    }
}
