using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Worldbuilder
{
    public partial class Window_MapEditor
    {
        private static bool RefreshRiverFeature(SurfaceTile tile)
        {
            var stored = tile.mutatorsNullable;
            TileMutatorDef previous = null;
            bool cleaned = false;
            for (int i = (stored?.Count ?? 0) - 1; i >= 0; i--)
            {
                var feature = stored[i];
                if (!IsStockRiverFeature(feature))
                    continue;
                if (previous == null)
                    previous = feature;
                else
                {
                    tile.RemoveMutator(feature);
                    cleaned = true;
                }
            }
            bool removed = false;
            foreach (var candidate in RiverFeatureChoices(tile, previous))
            {
                if (candidate == previous && !removed)
                    return cleaned;
                if (!GeologicalLandformsFeatures.IsOrdinaryFeature(candidate))
                    continue;

                // IsValidTile rejects the current feature even when we intend to replace it.
                if (previous != null && !removed)
                {
                    tile.RemoveMutator(previous);
                    removed = true;
                }
                if (!candidate.IsValidTile(tile.tile, tile.Layer))
                    continue;
                if (tile.mutatorsNullable?.Exists(other => Displaces(candidate, other)) == true)
                    continue;

                tile.AddMutator(candidate);
                return cleaned || candidate != previous;
            }

            if (previous != null && !removed)
                tile.RemoveMutator(previous);
            return previous != null;
        }

        private static bool IsStockRiverFeature(TileMutatorDef feature)
        {
            return feature != null && (feature == TileMutatorDefOf.River || feature == TileMutatorDefOf.Headwater
                || feature == TileMutatorDefOf.RiverDelta || feature == TileMutatorDefOf.RiverConfluence
                || feature == TileMutatorDefOf.RiverIsland);
        }

        private static IEnumerable<TileMutatorDef> RiverFeatureChoices(SurfaceTile tile, TileMutatorDef previous)
        {
            var links = tile.Rivers;
            if (links == null || links.Count == 0)
                yield break;

            if (ModsConfig.OdysseyActive)
            {
                var outlet = (SurfaceTile)links[0].neighbor.Tile;
                if (links.Count == 1 && tile.riverDist > outlet.riverDist)
                    yield return TileMutatorDefOf.Headwater;

                if (links.Count > 2)
                {
                    int dryNeighbors = 0;
                    foreach (var link in links)
                    {
                        var neighbor = (SurfaceTile)link.neighbor.Tile;
                        if (!neighbor.WaterCovered)
                            dryNeighbors++;
                        if (neighbor.riverDist < outlet.riverDist)
                            outlet = neighbor;
                    }
                    if (outlet.WaterCovered && dryNeighbors > 0 && tile.IsCoastal)
                        yield return TileMutatorDefOf.RiverDelta;
                    if (dryNeighbors > (outlet.WaterCovered ? 0 : 1))
                        yield return TileMutatorDefOf.RiverConfluence;
                }

                if (links.Count == 2 && previous == TileMutatorDefOf.RiverIsland)
                    yield return TileMutatorDefOf.RiverIsland;
            }
            yield return TileMutatorDefOf.River;
        }
    }
}
