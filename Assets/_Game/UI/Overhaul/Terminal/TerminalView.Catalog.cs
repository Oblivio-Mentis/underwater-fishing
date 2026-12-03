using System;
using System.Collections.Generic;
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

        internal UiFishTileView TutorialFishTile()
        {
            UiFishTileView nearest = null;
            float distance = float.PositiveInfinity;
            foreach (var species in speciesOrder)
            {
                if (!stockBySpecies.TryGetValue(species,out var counts) || counts.available <= 0) continue;
                var tile = catalogTiles[species];
                float height = Mathf.Abs(ViewportHeightOf(tile) - catalogScroll.viewport.rect.center.y);
                if (height >= distance) continue;
                nearest = tile;
                distance = height;
            }
            return nearest;
        }

        void RefreshCatalog()
        {
            stockBySpecies.Clear();
            foreach (var item in App.Context.View.tank)
            {
                if (item == null || item.IsSalvage || string.IsNullOrEmpty(item.species)) continue;
                stockBySpecies.TryGetValue(item.species, out var counts);
                if (App.Context.World.AvailableForPlanning(item))
                {
                    counts.available++;
                    if (FishRouteQuote.IsDraft(item)) counts.assigned++;
                }
                stockBySpecies[item.species] = counts;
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
                catalogTiles[key].SetStock(value.available, value.assigned);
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
