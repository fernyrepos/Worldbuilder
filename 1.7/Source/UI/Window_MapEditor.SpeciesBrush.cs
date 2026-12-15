using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Worldbuilder
{
    public partial class Window_MapEditor
    {
        private readonly List<TileMutatorDef> tileFeatures = new();
        private readonly List<TileMutatorDef> skippedFeatures = new();
        private readonly HashSet<PlanetTile> loadedPlantTiles = new();
        private readonly Dictionary<PlanetTile, Dictionary<TileMutatorDef, Def>> originalPlantChoices = new();
        private bool speciesStrokeStarted;
        private Def firstSkippedSpecies;
        private BiomeDef firstSkippedBiome;

        private bool PaintTileFeatures(Tile tile, List<TileMutatorDef> desired, bool hasLandforms, WorldComponent_TileSpecies storage)
        {
            if (brushSpecies.Count == 0 && !storage.HasChoices)
            {
                ApplyOrdinaryFeatures(tile, desired, retainedFeatures);
                return true;
            }
            skippedFeatures.Clear();
            foreach (var feature in desired)
            {
                if (brushSpecies.TryGetValue(feature, out var species))
                {
                    if (!TileFeatureSpecies.Eligible(feature, species, tile))
                    {
                        skippedFeatures.Add(feature);
                        if (firstSkippedSpecies == null)
                        {
                            firstSkippedSpecies = species;
                            firstSkippedBiome = tile.PrimaryBiome;
                        }
                        continue;
                    }
                    storage.Set(tile.tile, feature, species);
                }
                else if (TileFeatureSpecies.Supports(feature))
                    storage.Set(tile.tile, feature, null);
            }
            if (skippedFeatures.Count == 0)
            {
                ApplyOrdinaryFeatures(tile, desired, retainedFeatures);
                return true;
            }
            if (!hasLandforms && skippedFeatures.Count == desired.Count)
                return false;

            tileFeatures.Clear();
            foreach (var feature in desired)
                if (!skippedFeatures.Contains(feature))
                    tileFeatures.Add(feature);

            // A rejected replacement must not evict the existing feature in its category.
            if (tile.mutatorsNullable != null)
            {
                foreach (var existing in tile.mutatorsNullable)
                {
                    if (!IsEditableOrdinaryFeature(existing) || tileFeatures.Contains(existing))
                        continue;
                    bool protectedBySkip = skippedFeatures.Contains(existing) || AnyDisplaces(skippedFeatures, existing);
                    if (protectedBySkip && !AnyDisplaces(tileFeatures, existing))
                        tileFeatures.Add(existing);
                }
            }
            ApplyOrdinaryFeatures(tile, tileFeatures, retainedFeatures);
            return true;
        }

        private static bool AnyDisplaces(List<TileMutatorDef> features, TileMutatorDef existing)
        {
            foreach (var feature in features)
                if (Displaces(feature, existing))
                    return true;
            return false;
        }

        private void BeginSpeciesStroke()
        {
            if (speciesStrokeStarted)
                return;
            speciesStrokeStarted = true;
            if (Find.Maps is not { } maps)
                return;
            foreach (var map in maps)
                if (!map.IsPocketMap && map.Tile.Valid)
                    loadedPlantTiles.Add(map.Tile);
        }

        private void RememberLoadedMapPlants(Tile tile)
        {
            if (loadedPlantTiles.Count == 0 || !loadedPlantTiles.Remove(tile.tile))
                return;
            var choices = new Dictionary<TileMutatorDef, Def>();
            if (tile.mutatorsNullable != null)
            {
                foreach (var feature in tile.mutatorsNullable)
                    if (TileFeatureSpecies.IsPlantFeature(feature))
                        choices[feature] = TileFeatureSpecies.Current(feature, tile.tile);
            }
            originalPlantChoices.Add(tile.tile, choices);
        }

        private static bool PlantChoicesChanged(Tile tile, Dictionary<TileMutatorDef, Def> original)
        {
            int count = 0;
            if (tile.mutatorsNullable != null)
            {
                foreach (var feature in tile.mutatorsNullable)
                {
                    if (!TileFeatureSpecies.IsPlantFeature(feature))
                        continue;
                    if (!original.TryGetValue(feature, out var previous) || TileFeatureSpecies.Current(feature, tile.tile) != previous)
                        return true;
                    count++;
                }
            }
            return count != original.Count;
        }

        private void FinishSpeciesStroke()
        {
            if (!speciesStrokeStarted)
                return;
            if (originalPlantChoices.Count != 0 && Find.Maps is { } maps)
            {
                foreach (var map in maps)
                {
                    if (!map.IsPocketMap && map.Tile.Valid && originalPlantChoices.TryGetValue(map.Tile, out var previous) &&
                        PlantChoicesChanged(map.TileInfo, previous))
                        TileFeatureSpecies.RefreshPlants(map);
                }
            }
            originalPlantChoices.Clear();
            if (firstSkippedSpecies != null)
            {
                Messages.Message("WB_TileSpeciesSkipped".Translate(firstSkippedSpecies.LabelCap, firstSkippedBiome.LabelCap),
                    MessageTypeDefOf.RejectInput, false);
                firstSkippedSpecies = null;
                firstSkippedBiome = null;
            }
            loadedPlantTiles.Clear();
            speciesStrokeStarted = false;
        }
    }
}
