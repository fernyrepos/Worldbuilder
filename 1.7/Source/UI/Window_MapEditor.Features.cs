using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Worldbuilder
{
    public partial class Window_MapEditor
    {
        private readonly List<TileMutatorDef> retainedFeatures = new();
        private readonly HashSet<int> changedTerrainTiles = new();
        private readonly HashSet<int> changedBiomeTiles = new();
        private readonly HashSet<PlanetLayer> changedWaterLayers = new();
        private readonly List<PlanetTile> terrainNeighbors = new(6);
        private bool refreshAllLandforms;

        private static IEnumerable<TileMutatorDef> GetFeatureChoices()
        {
            var choices = DefDatabase<TileMutatorDef>.AllDefsListForReading
                .Where(GeologicalLandformsFeatures.IsOrdinaryFeature).ToList();
            if (Find.WorldSelector.SelectedLayer.IsRootSurface)
            {
                GeologicalLandformsFeatures.AddPickerLandforms(choices);
            }
            return choices.DistinctBy(def => def.defName, StringComparer.Ordinal).OrderBy(def => def.label);
        }

        private void CopyFeatures(Tile tile)
        {
            selectedFeatures.Clear();
            brushSpecies.Clear();
            selectedFeatureEntry = null;
            if (tile.mutatorsNullable != null)
            {
                foreach (var feature in tile.mutatorsNullable)
                {
                    if (IsEditableOrdinaryFeature(feature))
                    {
                        selectedFeatures.Add(feature);
                        if (TileFeatureSpecies.Supports(feature) && TileFeatureSpecies.Current(feature, tile.tile) is { } species)
                            brushSpecies[feature] = species;
                    }
                }
            }
            GeologicalLandformsFeatures.CopyLandforms(tile, selectedFeatures);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            selectedFeatures.RemoveAll(feature => !seen.Add(feature.defName));
        }

        private static bool IsEditableOrdinaryFeature(TileMutatorDef feature)
        {
            return feature?.defName != null
                && DefDatabase<TileMutatorDef>.GetNamedSilentFail(feature.defName) == feature
                && GeologicalLandformsFeatures.IsOrdinaryFeature(feature);
        }

        private static List<TileMutatorDef> GetOrdinarySelection(List<TileMutatorDef> selected)
        {
            var result = new List<TileMutatorDef>(selected.Count);
            foreach (var feature in selected)
            {
                if (!IsEditableOrdinaryFeature(feature) || result.Contains(feature))
                {
                    continue;
                }
                for (int i = result.Count - 1; i >= 0; i--)
                {
                    if (Displaces(feature, result[i]))
                    {
                        result.RemoveAt(i);
                    }
                }
                result.Add(feature);
            }
            return result;
        }

        private static bool Displaces(TileMutatorDef incoming, TileMutatorDef current)
        {
            foreach (var category in current.categories)
            {
                if (incoming.overrideCategories.Contains(category)
                    || (incoming.priority >= current.priority && incoming.categories.Contains(category)))
                {
                    return true;
                }
            }
            return false;
        }

        private static void ApplyOrdinaryFeatures(Tile tile, List<TileMutatorDef> desired, List<TileMutatorDef> retained)
        {
            retained.Clear();
            var stored = tile.mutatorsNullable;
            if (stored != null)
            {
                for (int i = stored.Count - 1; i >= 0; i--)
                {
                    var feature = stored[i];
                    if (feature == null)
                    {
                        stored.RemoveAt(i);
                        GeologicalLandformsFeatures.InvalidateTile(tile);
                    }
                    else if (IsEditableOrdinaryFeature(feature))
                    {
                        if (!desired.Contains(feature) || retained.Contains(feature))
                        {
                            tile.RemoveMutator(feature);
                            if (!desired.Contains(feature) && TileFeatureSpecies.Supports(feature))
                                WorldComponent_TileSpecies.For(Find.World)?.Set(tile.tile, feature, null);
                        }
                        else
                        {
                            retained.Add(feature);
                        }
                    }
                }
            }

            foreach (var feature in desired)
            {
                if (tile.mutatorsNullable?.Contains(feature) == true)
                {
                    continue;
                }
                if (retained.Contains(feature))
                {
                    // An earlier addition displaced this existing feature. Its worker already ran.
                    tile.mutatorsNullable.Add(feature);
                    tile.mutatorsNullable.SortBy(def => def.genOrder);
                    GeologicalLandformsFeatures.InvalidateTile(tile);
                }
                else
                {
                    tile.AddMutator(feature);
                }
            }
        }

        private void RecordTerrainChange(Tile tile, bool biomeChanged, bool waterCoverageChanged)
        {
            if (!GeologicalLandformsFeatures.CanEdit(tile))
                return;

            if (biomeChanged)
                changedBiomeTiles.Add(tile.tile.tileId);
            refreshAllLandforms |= waterCoverageChanged && tile is SurfaceTile { potentialRivers.Count: > 0 };
            if (refreshAllLandforms)
                return;

            changedTerrainTiles.Add(tile.tile.tileId);
            tile.Layer.GetTileNeighbors(tile.tile, terrainNeighbors);
            foreach (var neighbor in terrainNeighbors)
                changedTerrainTiles.Add(neighbor.tileId);
        }

        private void FinishTerrainStroke()
        {
            FinishSpeciesStroke();
            foreach (var layer in changedWaterLayers)
                layer.SetDirty<WorldDrawLayer_Roads>();
            changedWaterLayers.Clear();

            if (!refreshAllLandforms && changedTerrainTiles.Count == 0)
                return;

            GeologicalLandformsFeatures.RefreshTerrain(changedTerrainTiles, refreshAllLandforms, changedBiomeTiles);
            changedTerrainTiles.Clear();
            changedBiomeTiles.Clear();
            refreshAllLandforms = false;
        }

        public override void PostClose()
        {
            dragging = false;
            CancelEditing();
            if (update)
                FinishBrushRedraw();
            else
                ResetBrushPreview();
            if (Find.World?.grid is { } grid)
            {
                foreach (var layer in grid.PlanetLayers.Values)
                    layer.GetLayer<WorldDrawLayer_SelectedTiles>()?.ClearBrushHighlight();
            }
            base.PostClose();
        }
    }
}
